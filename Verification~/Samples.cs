using System;
using System.IO;
using MusafirEx.ZoidsVSIII2Unity;
using MusafirEx.ZoidsVSIII2Unity.Tests;

internal static partial class Program
{
    static void Samples()
    {
        byte[] FileBytes(string file) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "ReaderCheck", file));
        Check(Convert.ToBase64String(FileBytes("Triangle.zvsdat")) == Synthetic.GameCube, "UPM sample model");
        Check(Convert.ToBase64String(FileBytes("Triangle.zvsbank")) == Synthetic.ZoidsPC, "UPM sample bank");
        var voice = VoiceScripts.Read(FileBytes("Pilot.zvssc"), SourceOrder.Auto);
        Check(voice.rules[0].condition == "Pilot" && voice.rules[0].value == 29 && voice.rules[0].choices[3] == -1,
            "UPM sample pilot");
        var mission = Mission.Read(FileBytes("Mission.zvsmg"), SourceOrder.Auto);
        Check(mission.stage == 42 && mission.units[0].x == -15 && mission.units[1].z == -9, "UPM sample spawns");
        Check(mission.waves[0].active && mission.waves[0].count == 2 && mission.waves[0].frames == 300, "UPM sample wave");
    }
}
