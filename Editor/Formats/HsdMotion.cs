using System;
using System.Collections.Generic;
using System.IO;
using static MusafirEx.ZoidsVSIII2Unity.BinaryData;

namespace MusafirEx.ZoidsVSIII2Unity
{
    internal struct MotionKey
    {
        internal int Frame, Mode;
        internal float Value, In, Out;
    }

    internal sealed class Track
    {
        internal readonly List<MotionKey> Keys = new List<MotionKey>();

        internal float Sample(float frame, float rest)
        {
            if (Keys.Count == 0 || frame < Keys[0].Frame) return rest;
            int lo = 0, hi = Keys.Count;
            while (lo + 1 < hi)
            {
                int mid = (lo + hi) / 2;
                if (Keys[mid].Frame > frame) hi = mid;
                else lo = mid;
            }
            MotionKey a = Keys[lo];
            if (hi == Keys.Count || a.Mode == 1 || a.Mode == 6) return a.Value;
            MotionKey b = Keys[hi];
            float span = b.Frame - a.Frame, t = (frame - a.Frame) / span;
            if (a.Mode == 2) return a.Value + (b.Value - a.Value) * t;
            float u = 1 - t;
            return a.Value * (1 + 2 * t) * u * u + b.Value * (1 + 2 * u) * t * t
                   + span * t * u * (u * a.Out - t * b.In);
        }
    }

    internal sealed class Motion
    {
        internal int Index;
        internal bool Bank, Loop;
        internal float End;
        internal readonly Dictionary<int, Track[]> Tracks = new Dictionary<int, Track[]>();
    }

    internal sealed partial class HsdArchive
    {
        private int ReadVar(ref int p, int end)
        {
            int number = 0;
            for (int shift = 0; shift < 21; shift += 7)
            {
                Require(p < end, "Truncated packed integer.");
                int b = keys.U8(p++);
                number |= (b & 127) << shift;
                if (b < 128) return number;
            }
            throw new InvalidDataException("Excessive packed integer.");
        }

        private float Scalar(ref int p, int end, int format)
        {
            int kind = format >> 5;
            int bytes = kind == 0 ? 4 : kind <= 2 ? 2 : 1;
            Require(p <= end - bytes, "Truncated animation value.");
            int at = p;
            p += bytes;
            if (format == 0) return keys.F32(at);
            float n;
            switch (kind)
            {
                case 1: n = keys.I16(at); break;
                case 2: n = keys.U16(at); break;
                case 3: n = unchecked((sbyte)keys.U8(at)); break;
                case 4: n = keys.U8(at); break;
                default: throw new InvalidDataException("Unsupported animation number.");
            }
            return n / (1u << (format & 31));
        }

        internal Track ReadTrack(int p, int length, int start, int valueFormat, int slopeFormat)
        {
            keys.Check(p, length);
            Require(length > 0 && start >= -32768 && start <= 32767, "Invalid track size or start.");
            int end = p + length, frame = -start;
            var track = new Track();
            // SLP inserts an incoming tangent for the next value without advancing time.
            float? pending = null;
            while (p < end)
            {
                int tag = keys.U8(p++), mode = tag & 15;
                int count = 1 + ((tag >> 4) & 7);
                if (tag >= 128) count += ReadVar(ref p, end) << 3;
                Require(mode >= 1 && mode <= 6 && count <= 65535, "Invalid FObj packet.");
                for (int k = 0; k < count; k++)
                {
                    Require(--keysLeft >= 0, "Animation key limit exceeded.");
                    if (mode == 5)
                    {
                        pending = Scalar(ref p, end, slopeFormat);
                        continue;
                    }
                    float value = Scalar(ref p, end, valueFormat);
                    float slope = mode == 4 ? Scalar(ref p, end, slopeFormat) : 0;
                    var key = new MotionKey { Frame = frame, Mode = mode, Value = value, In = pending ?? slope, Out = slope };
                    if (pending.HasValue && track.Keys.Count > 0)
                    {
                        int prev = track.Keys.Count - 1;
                        MotionKey a = track.Keys[prev];
                        a.Mode = 5;
                        if (mode == 3 || mode == 4) { a.Out = pending.Value; key.In = slope; }
                        track.Keys[prev] = a;
                    }
                    pending = null;
                    track.Keys.Add(key);
                    if (p < end)
                    {
                        int wait = ReadVar(ref p, end);
                        Require(wait <= 65535 && frame <= 1000000 - wait, "Invalid frame interval.");
                        frame += wait;
                    }
                    else Require(k + 1 == count, "Incomplete key packet.");
                }
            }
            Require(track.Keys.Count != 0 && !pending.HasValue, "Incomplete animation track.");
            return track;
        }

        private void AnimateJoint(Model model, Motion motion, int index, int node, HashSet<int> seen)
        {
            Require(--motionNodesLeft >= 0 && seen.Add(node), "Animation graph is cyclic or too large.");
            int obj = Pointer(node + 2 * ptr);
            if (obj >= 0)
            {
                float end = Data.F32(obj + 4);
                Require(end >= 0 && end <= 65535, "Invalid end frame.");
                motion.End = Math.Max(motion.End, end);
                motion.Loop |= (Data.I32(obj) & 0x20000000) != 0;
                foreach (int f in Chain(Pointer(obj + 8), 0, 256))
                {
                    int format = f + ptr + 8;
                    int channel = Data.U8(format);
                    if (channel == 4 || channel < 1 || channel > 10) continue;
                    int length = Data.I32(f + ptr);
                    if (length == 0) continue;
                    var track = ReadTrack(Required(f + At(16, 24)), length, (int)Data.F32(f + ptr + 4),
                        Data.U8(format + 1), Data.U8(format + 2));
                    if (!motion.Tracks.TryGetValue(index, out Track[] channels))
                        motion.Tracks.Add(index, channels = new Track[11]);
                    channels[channel] = track;
                }
            }
            int child = Pointer(node);
            foreach (int childIndex in model.Joints[index].Children)
            {
                if (child < 0) break;
                AnimateJoint(model, motion, childIndex, child, seen);
                child = Pointer(child + ptr);
            }
            if (child >= 0) Warn($"Motion {motion.Index}: unmatched child under joint {index}.");
        }

        private void Motions(Model model, int list, bool bank)
        {
            int id = 0;
            foreach (int top in Table(list, 1024))
            {
                var clip = new Motion { Index = id++, Bank = bank };
                try
                {
                    int start = 0, node = top;
                    if (bank)
                    {
                        // VS III applies the bank below the root. The base archive owns its rest pose.
                        node = Pointer(top);
                        if (node < 0 || model.Joints[0].Children.Count == 0)
                        {
                            Warn($"Motion {clip.Index}: missing bank or skeleton child.");
                            continue;
                        }
                        start = model.Joints[0].Children[0];
                    }
                    AnimateJoint(model, clip, start, node, new HashSet<int>());
                    if (clip.Tracks.Count == 0) continue;
                    if (clip.End == 0)
                        foreach (var channels in clip.Tracks.Values)
                            foreach (var track in channels)
                                if (track != null) clip.End = Math.Max(clip.End, track.Keys[track.Keys.Count - 1].Frame);
                    Require(clip.End <= 65535, "Motion too long.");
                    model.Clips.Add(clip);
                }
                catch (InvalidDataException ex) { Warn($"Motion {clip.Index} skipped. {ex.Message}"); }
            }
        }
    }
}
