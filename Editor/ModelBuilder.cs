using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;
using UnityEngine.Rendering;

namespace MusafirEx.ZoidsVSIII2Unity
{
    internal sealed class ModelBuilder
    {
        [Serializable]
        private sealed class Report
        {
            public string layout;
            public bool paired, bankAvailable;
            public string bankPath;
            public int embeddedAnimations, bankAnimations;
            public int symbols, relocations, models, joints, meshes, triangles, textures, animations;
            public int jointReferences, activeJointReferences, ikJoints, ikChains, ikCoveredJoints, referenceBakeSkipped, unsupportedReferences;
            public long ikFrameAttempts, ikFrameSolved, expressionAttempts, expressionSolved;
            public int expressionReferences, decodedExpressions, ikLimitReferences, rotationLimitReferences;
            public bool resolveRestPose;
            public int restPoseChangedJoints, inverseBindSamples;
            public long restPoseIKAttempts, restPoseIKSolved, restPoseExpressionAttempts, restPoseExpressionSolved;
            public float rawBindMaxDistance, solvedBindMaxDistance, rawBindMaxBasisError, solvedBindMaxBasisError;
            public string[] bindDiagnostics;
            public string envelopeSpace;
            public int envelopeOwnerSpaceParts, envelopeRootParts, envelopeFallbackParts;
            public string[] geometryDiagnostics;
            public int remappedMaterials, generatedMaterials, mergedMaterialSources, hiddenMaterialSlotsSkipped;
            public int visibleRenderers, materialSourceCount;
            public string[] materialBindings;
            public string textureSource, textureStatus, texturePath, textureTarget;
            public string[] referenceDetails;
            public string[] warnings;
        }

        private readonly ZoidsImporter options;
        private readonly AssetImportContext ctx;
        private readonly HsdArchive archive;
        private readonly Report report = new Report();
        private readonly List<string> referenceDetails = new List<string>();
        private readonly List<string> bindDiagnostics = new List<string>();
        private readonly List<string> geometryDiagnostics = new List<string>();
        private readonly Dictionary<int, Material> materials = new Dictionary<int, Material>();
        private readonly Dictionary<(Color tint, byte[] pixels, int width, int height), Material> equivalentMaterials =
            new Dictionary<(Color tint, byte[] pixels, int width, int height), Material>();
        private readonly Dictionary<(Color tint, byte[] pixels, int width, int height), string> equivalentMaterialIds =
            new Dictionary<(Color tint, byte[] pixels, int width, int height), string>();
        private readonly List<string> materialBindings = new List<string>();
        private readonly Dictionary<int, string> materialIds = new Dictionary<int, string>();
        private readonly Dictionary<byte[], Texture2D> textures = new Dictionary<byte[], Texture2D>();
        private byte[] targetPixels, variantPixels;
        private Texture2D customImage;
        private readonly ClipBuilder clips;
        private readonly Matrix4x4 conversion;

        internal ModelBuilder(ZoidsImporter options, AssetImportContext ctx, HsdArchive archive)
        {
            this.options = options;
            this.ctx = ctx;
            this.archive = archive;
            clips = new ClipBuilder(options);
            conversion = Matrix4x4.Scale(new Vector3(options.mirrorX ? -1 : 1, 1, 1) * options.scale);
        }

        internal void Create(string name, bool paired, string bankPath, bool bankAvailable)
        {
            report.layout = archive.Layout;
            report.resolveRestPose = options.resolveRestPose;
            report.paired = paired;
            report.bankPath = bankPath;
            report.bankAvailable = bankAvailable;
            report.symbols = archive.Symbols;
            report.relocations = archive.Relocations;
            PrepareTexture();
            var root = new GameObject(name);
            ctx.AddObjectToAsset("model", root);
            ctx.SetMainObject(root);
            for (int i = 0; i < archive.Models.Count; i++)
            {
                Model model = archive.Models[i];
                if (model.Joints.Count == 0) continue;
                BuildModel(model, i, root.transform);
                report.models++;
            }
            if (report.models == 0)
                ctx.LogImportError("No skeleton found. Select the base .dat together with its sibling _b.dat.");
            else if (options.importGeometry && report.meshes == 0)
                archive.Warn("The archive produced a skeleton without renderable triangles.");
            if (report.animations > 0) root.AddComponent<Animator>();
            report.referenceDetails = referenceDetails.ToArray();
            report.bindDiagnostics = bindDiagnostics.ToArray();
            report.envelopeSpace = options.envelopeSpace.ToString();
            report.geometryDiagnostics = geometryDiagnostics.ToArray();
            report.materialBindings = materialBindings.ToArray();
            report.materialSourceCount = materials.Count;
            if (report.restPoseIKAttempts > report.restPoseIKSolved || report.restPoseExpressionAttempts > report.restPoseExpressionSolved)
                archive.Warn("Some rest pose constraints could not be evaluated.");
            report.referenceBakeSkipped = clips.ReferenceBakeSkipped;
            report.ikFrameAttempts = clips.IKFrameAttempts;
            report.ikFrameSolved = clips.IKFrameSolved;
            report.expressionAttempts = clips.ExpressionAttempts;
            report.expressionSolved = clips.ExpressionSolved;
            if (report.expressionAttempts > report.expressionSolved) archive.Warn("Some expression evaluations were skipped.");
            if (report.ikFrameSolved < report.ikFrameAttempts) archive.Warn("Some IK frame solves were skipped (degenerate target or dependency).");
            if (report.referenceBakeSkipped > 0) archive.Warn("Joint reference bake budget reached; raw animation was retained for some clips.");
            if (report.ikJoints > report.ikCoveredJoints) archive.Warn("Some IK joints remain outside supported chains.");
            if (!options.bakeIKChains && report.ikChains > 0) archive.Warn("IK chain baking is disabled.");
            report.warnings = archive.Warnings.ToArray();
            if (report.warnings.Length > 0)
                ctx.LogImportWarning($"{ctx.assetPath}: {report.warnings.Length} import warnings. {report.warnings[0]} See the import report.");
            var summary = new TextAsset(JsonUtility.ToJson(report, true)) { name = name + "_ImportReport" };
            ctx.AddObjectToAsset("report", summary);
        }

        private static Transform Child(string name, Transform parent)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            return t;
        }

        private void BuildModel(Model model, int index, Transform root)
        {
            string label = $"Model_{index:D2}";
            Transform holder = Child(label, root);
            var bones = new Transform[model.Joints.Count];
            var names = new HashSet<string>();
            report.joints += bones.Length;
            report.ikChains += ClipBuilder.CountIKChains(model, out int covered);
            report.ikCoveredJoints += covered;
            for (int j = 0; j < bones.Length; j++)
            {
                Joint joint = model.Joints[j];
                if (((joint.Flags >> 21) & 3) != 0) report.ikJoints++;
                foreach (var reference in joint.References)
                {
                    report.jointReferences++;
                    if (reference.Active) report.activeJointReferences++;
                    if (reference.Type == 0x30000000)
                    {
                        report.expressionReferences++;
                        if (ClipBuilder.SupportedExpression(reference)) report.decodedExpressions++;
                    }
                    if (ClipBuilder.SupportedIKLimit(joint, reference)) report.ikLimitReferences++;
                    if (ClipBuilder.SupportedRotationLimit(joint, reference)) report.rotationLimitReferences++;
                    if (!ClipBuilder.SupportedRotationLimit(joint, reference) && !ClipBuilder.SupportedIKLimit(joint, reference) && !ClipBuilder.SupportedExpression(reference) && reference.Type != 0x40000000 && (reference.Type != 0x10000000 || reference.Target < 0 || reference.Subtype < 1 || reference.Subtype > 4))
                        report.unsupportedReferences++;
                    if (referenceDetails.Count < 1024)
                        referenceDetails.Add($"{label}/{joint.Name} jointKind={(joint.Flags >> 21) & 3} flags=0x{reference.Flags:X8} target=" +
                            (reference.Target >= 0 ? model.Joints[reference.Target].Name : "-") +
                            (reference.Type == 0x40000000 ? $" length={reference.Length:R} roll={reference.Roll:R}" : "") +
                            (reference.Type == 0x20000000 ? $" limit={reference.Limit:R}" : "") +
                            (reference.Type == 0x30000000 ? $" bytecode={(reference.Code == null ? "unsupported" : reference.Code.Length.ToString())} inputs={reference.Inputs.Count}" : ""));
                }
                string id = joint.Name.Replace('/', '_').Replace('\\', '_').Trim();
                if (id.Length == 0) id = $"joint_{j:D4}";
                while (!names.Add(id)) id += "_" + j;
                var t = bones[j] = Child(id, joint.Parent < 0 ? holder : bones[joint.Parent]);
                t.localPosition = clips.Position(joint.Position);
                t.localRotation = clips.Rotation(joint.Rotation);
                t.localScale = Vector(joint.Scale);
            }
            // Check inverse-bind residuals before and after the rest solve. This
            // is a diagnostic, not an assumption that the archive's default pose
            // must be identical to its skin bind pose.
            var bindingJoints = new HashSet<int>();
            foreach (var part in model.Parts)
                if (part.Envelope)
                    foreach (var slot in part.Palette)
                        foreach (var influence in slot)
                            if (model.Joints[influence.Joint].InverseBind != null) bindingJoints.Add(influence.Joint);
            var rawBind = new Dictionary<int, Vector2>();
            foreach (int j in bindingJoints) rawBind[j] = BindResidual(model.Joints[j], bones[j], holder);
            clips.ResolveRestPose(model, bones, out int changed, out long ikAttempts, out long ikSolved,
                out long expAttempts, out long expSolved);
            report.restPoseChangedJoints += changed;
            report.restPoseIKAttempts += ikAttempts;
            report.restPoseIKSolved += ikSolved;
            report.restPoseExpressionAttempts += expAttempts;
            report.restPoseExpressionSolved += expSolved;
            foreach (int j in bindingJoints)
            {
                Vector2 raw = rawBind[j], solved = BindResidual(model.Joints[j], bones[j], holder);
                report.inverseBindSamples++;
                report.rawBindMaxDistance = Mathf.Max(report.rawBindMaxDistance, raw.x);
                report.solvedBindMaxDistance = Mathf.Max(report.solvedBindMaxDistance, solved.x);
                report.rawBindMaxBasisError = Mathf.Max(report.rawBindMaxBasisError, raw.y);
                report.solvedBindMaxBasisError = Mathf.Max(report.solvedBindMaxBasisError, solved.y);
                if (bindDiagnostics.Count < 128)
                    bindDiagnostics.Add($"{label}/{model.Joints[j].Name}: distance {raw.x:G5} -> {solved.x:G5}; basis {raw.y:G5} -> {solved.y:G5}");
            }
            int partIndex = 0;
            foreach (var part in model.Parts)
            {
                string id = $"{label}_Mesh_{partIndex++:D4}";
                MeshPart(model, part, holder, bones, id);
            }
            foreach (var motion in model.Clips)
            {
                string id = label + (motion.Bank ? "_Bank_" : "_Motion_") + motion.Index.ToString("D3");
                try
                {
                    AnimationClip clip = clips.Build(id, root, bones, model, motion);
                    ctx.AddObjectToAsset(id, clip);
                    report.animations++;
                    if (motion.Bank) report.bankAnimations++;
                    else report.embeddedAnimations++;
                }
                catch (InvalidDataException ex)
                {
                    archive.Warn(id + " skipped. " + ex.Message);
                }
            }
        }

        private static Vector3 Vector(Vec v) => new Vector3(v.X, v.Y, v.Z);

        private Matrix4x4 Bind(Joint joint, Transform bone, Transform holder, bool envelope)
        {
            if (!envelope || joint.InverseBind == null)
                return bone.worldToLocalMatrix * holder.localToWorldMatrix;
            var bind = Matrix4x4.identity;
            for (int i = 0; i < 12; i++) bind[i / 4, i % 4] = joint.InverseBind[i];
            return conversion * bind * conversion.inverse;
        }

        private Vector2 BindResidual(Joint joint, Transform bone, Transform holder)
        {
            Matrix4x4 residual = holder.worldToLocalMatrix * bone.localToWorldMatrix * Bind(joint, bone, holder, true);
            float distance = new Vector3(residual[0, 3], residual[1, 3], residual[2, 3]).magnitude / options.scale;
            float basis = 0;
            for (int row = 0; row < 3; row++)
                for (int column = 0; column < 3; column++)
                    basis = Mathf.Max(basis, Mathf.Abs(residual[row, column] - (row == column ? 1 : 0)));
            return new Vector2(distance, basis);
        }

        // HSD envelope renderers have two coordinate conventions. An envelope
        // on a skeleton root uses joint-local coordinates for a full-weight
        // slot. Other owners supply a right-side model-node matrix to *every*
        // slot, including full-weight slots. Preserve the original bind data
        // and convert the vertex instead of changing the animation hierarchy.
        // The right-side matrix is evaluated in resolved rest pose. A changing
        // owner-to-skeleton relation during playback is not yet baked dynamically.
        private bool TryEnvelopeOwnerSpace(Model model, Part part, Transform holder,
            Transform[] bones, out Matrix4x4 right, out string diagnostic)
        {
            right = Matrix4x4.identity;
            diagnostic = "not an envelope";
            if (!part.Envelope) return false;
            if (options.envelopeSpace != EnvelopeSpaceMode.HsdModelNode)
            {
                diagnostic = options.envelopeSpace.ToString();
                return false;
            }
            const uint skeleton = 1, skeletonRoot = 2;
            int owner = part.Owner;
            if ((model.Joints[owner].Flags & skeletonRoot) != 0)
            {
                report.envelopeRootParts++;
                diagnostic = "skeleton root (joint-local full-weight)";
                return false;
            }
            int ancestor = owner;
            while (ancestor >= 0 && (model.Joints[ancestor].Flags & (skeleton | skeletonRoot)) == 0)
                ancestor = model.Joints[ancestor].Parent;
            if (ancestor < 0)
            {
                report.envelopeFallbackParts++;
                diagnostic = "no skeleton ancestor; legacy";
                return false;
            }
            Joint anchor = model.Joints[ancestor];
            Matrix4x4 ownerMatrix = holder.worldToLocalMatrix * bones[owner].localToWorldMatrix;
            Matrix4x4 ancestorMatrix = holder.worldToLocalMatrix * bones[ancestor].localToWorldMatrix;
            if (ancestor == owner)
            {
                if (anchor.InverseBind == null)
                {
                    report.envelopeFallbackParts++;
                    diagnostic = "skeleton owner missing inverse bind; legacy";
                    return false;
                }
                right = Bind(anchor, bones[ancestor], holder, true).inverse;
            }
            else
            {
                if ((anchor.Flags & skeletonRoot) == 0)
                {
                    if (anchor.InverseBind == null)
                    {
                        report.envelopeFallbackParts++;
                        diagnostic = "skeleton ancestor missing inverse bind; legacy";
                        return false;
                    }
                    ancestorMatrix *= Bind(anchor, bones[ancestor], holder, true);
                }
                right = ancestorMatrix.inverse * ownerMatrix;
            }
            float determinant = right.determinant;
            if (float.IsNaN(determinant) || float.IsInfinity(determinant) || Mathf.Abs(determinant) < 1e-12f)
            {
                report.envelopeFallbackParts++;
                right = Matrix4x4.identity;
                diagnostic = "invalid owner-space matrix; legacy";
                return false;
            }
            report.envelopeOwnerSpaceParts++;
            Vector3 offset = new Vector3(right[0, 3], right[1, 3], right[2, 3]);
            diagnostic = $"owner-space via {anchor.Name}, right offset={offset.ToString("F4")}, det={determinant:G5}";
            return true;
        }

        private static BoneWeight Weight(Influence[] slot, Dictionary<int, int> indices)
        {
            var w = new BoneWeight { boneIndex0 = indices[slot[0].Joint], weight0 = slot[0].Weight };
            if (slot.Length > 1) { w.boneIndex1 = indices[slot[1].Joint]; w.weight1 = slot[1].Weight; }
            if (slot.Length > 2) { w.boneIndex2 = indices[slot[2].Joint]; w.weight2 = slot[2].Weight; }
            if (slot.Length > 3) { w.boneIndex3 = indices[slot[3].Joint]; w.weight3 = slot[3].Weight; }
            return w;
        }

        private void MeshPart(Model model, Part part, Transform holder, Transform[] bones, string id)
        {
            bool skin = part.Envelope || part.Palette.Count > 1;
            int n = part.Vertices.Count;
            var positions = new Vector3[n];
            var normals = part.HasNormals ? new Vector3[n] : null;
            var uv = part.HasUv ? new Vector2[n] : null;
            var weights = skin ? new BoneWeight[n] : null;
            var indices = new Dictionary<int, int>();
            var references = new List<Transform>();
            var binds = new List<Matrix4x4>();
            var toBindSpace = new Matrix4x4[part.Palette.Count];
            var toNormalSpace = new Matrix4x4[part.Palette.Count];
            var boneWeights = new BoneWeight[part.Palette.Count];
            bool ownerSpace = TryEnvelopeOwnerSpace(model, part, holder, bones, out Matrix4x4 right, out string spaceDiagnostic);
            bool allBindSpace = part.Envelope && options.envelopeSpace == EnvelopeSpaceMode.AllBindSpace;
            int singleSlots = 0, blendedSlots = 0;
            if (skin)
            {
                for (int slot = 0; slot < part.Palette.Count; slot++)
                {
                    var influences = part.Palette[slot];
                    foreach (var influence in influences)
                    {
                        int j = influence.Joint;
                        if (indices.ContainsKey(j)) continue;
                        indices.Add(j, references.Count);
                        references.Add(bones[j]);
                        binds.Add(Bind(model.Joints[j], bones[j], holder, part.Envelope));
                    }
                    Matrix4x4 bind = binds[indices[influences[0].Joint]];
                    if (influences.Length == 1) singleSlots++; else blendedSlots++;
                    // For owner-space envelopes even a full-weight slot uses the
                    // archived inverse bind; the model-node transform belongs on
                    // the right of it. Root envelopes retain the joint-local path.
                    Matrix4x4 vertexMatrix = ownerSpace ? right :
                        (!allBindSpace && influences.Length == 1 ? bind.inverse : Matrix4x4.identity);
                    toBindSpace[slot] = vertexMatrix;
                    toNormalSpace[slot] = vertexMatrix.inverse.transpose;
                    boneWeights[slot] = Weight(influences, indices);
                }
            }
            for (int i = 0; i < n; i++)
            {
                var v = part.Vertices[i];
                Vector3 pos = clips.Position(v.Position);
                Vector3 normal = Vector(v.Normal);
                if (options.mirrorX) normal.x = -normal.x;
                if (skin)
                {
                    pos = toBindSpace[v.Slot].MultiplyPoint3x4(pos);
                    normal = toNormalSpace[v.Slot].MultiplyVector(normal);
                    weights[i] = boneWeights[v.Slot];
                }
                positions[i] = pos;
                if (normals != null) normals[i] = normal.normalized;
                if (uv != null) uv[i] = new Vector2(v.U, options.flipV ? 1 - v.V : v.V);
            }
            int[] faces = part.Triangles.ToArray();
            if (options.mirrorX ^ options.reverseWinding)
                for (int i = 0; i < faces.Length; i += 3)
                {
                    int tmp = faces[i + 1];
                    faces[i + 1] = faces[i + 2];
                    faces[i + 2] = tmp;
                }
            var mesh = new Mesh { name = id, indexFormat = n > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.vertices = positions;
            mesh.triangles = faces;
            if (uv != null) mesh.uv = uv;
            if (normals != null) mesh.normals = normals;
            else mesh.RecalculateNormals();
            if (uv != null) mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            var go = Child(id, skin ? holder : bones[part.Owner]).gameObject;
            Renderer renderer;
            if (skin)
            {
                mesh.bindposes = binds.ToArray();
                mesh.boneWeights = weights;
                var sr = go.AddComponent<SkinnedMeshRenderer>();
                sr.bones = references.ToArray();
                sr.rootBone = holder;
                sr.sharedMesh = mesh;
                sr.localBounds = mesh.bounds;
                sr.updateWhenOffscreen = true;
                renderer = sr;
            }
            else
            {
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                renderer = go.AddComponent<MeshRenderer>();
            }
            renderer.enabled = (model.Joints[part.Owner].Flags & 0x10) == 0;
            if (geometryDiagnostics.Count < 128)
            {
                Joint owner = model.Joints[part.Owner];
                geometryDiagnostics.Add($"{id}: {(skin ? "skinned" : "rigid")}, owner={owner.Name} flags=0x{owner.Flags:X8}, enabled={renderer.enabled}, vertices={n}, singleSlots={singleSlots}, blendedSlots={blendedSlots}, {spaceDiagnostic}, meshBoundsCenter={mesh.bounds.center.ToString("F4")}, meshBoundsSize={mesh.bounds.size.ToString("F4")}");
            }
            if (renderer.enabled) report.visibleRenderers++;
            if (renderer.enabled || options.importHiddenMaterials)
            {
                renderer.sharedMaterial = GetMaterial(part.Material);
                if (materialBindings.Count < 512)
                    materialBindings.Add($"{id}: {MaterialId(part.Material)} -> {materialIds[part.Material]} ({renderer.sharedMaterial.name})");
            }
            else
            {
                // Keep hidden geometry and its transform paths, but omit the
                // unused material slot. Enabling hidden materials restores it.
                renderer.sharedMaterials = new Material[0];
                report.hiddenMaterialSlotsSkipped++;
                if (materialBindings.Count < 512) materialBindings.Add($"{id}: hidden material omitted");
            }
            ctx.AddObjectToAsset(id, mesh);
            report.meshes++;
            report.triangles += faces.Length / 3;
        }

        private void PrepareTexture()
        {
            report.textureSource = options.textureSource.ToString();
            report.textureStatus = "Embedded textures";
            if (!options.importGeometry || !options.importTextures)
            {
                report.textureStatus = "Texture selection disabled with geometry or texture import";
                return;
            }
            if (options.textureSource == ZoidsTextureSource.Embedded) return;
            try
            {
                SurfaceData replacement = null;
                Texture2D custom = null;
                if (options.textureSource == ZoidsTextureSource.TplVariant)
                {
                    string path = TextureVariants.PathFor(ctx.assetPath, options.textureVariant);
                    report.texturePath = path;
                    ctx.DependsOnSourceAsset(path);
                    var images = TplReader.Read(BinaryData.Load(path), archive.Warn);
                    BinaryData.Require(images.Length == 1, "Variant must contain exactly one image. Use a custom Texture2D for multi-image TPL.");
                    replacement = images[0];
                }
                else
                {
                    custom = options.customTexture;
                    BinaryData.Require(custom, "Select a custom Texture2D.");
                    string path = AssetDatabase.GetAssetPath(custom);
                    BinaryData.Require(!string.IsNullOrEmpty(path) && path != ctx.assetPath && !ZoidsImporter.IsModelPath(path),
                        "Custom Texture2D must be an independent asset, not a sub-asset of this model.");
                    ctx.DependsOnArtifact(path);
                    report.texturePath = path;
                }

                // Only consider textures used on visible, UV-mapped geometry. An explicit
                // material ID overrides the automatic largest-unique-atlas decision.
                var candidates = new Dictionary<byte[], (int address, SurfaceData surface)>();
                foreach (var model in archive.Models)
                foreach (var part in model.Parts)
                {
                    if (!part.HasUv || part.Triangles.Count == 0 ||
                        (model.Joints[part.Owner].Flags & 0x10) != 0) continue;
                    if (!archive.Materials.TryGetValue(part.Material, out SurfaceData surface) || surface.Pixels == null) continue;
                    if (!string.IsNullOrEmpty(options.textureTarget) && MaterialId(part.Material) != options.textureTarget) continue;
                    if (replacement != null && (surface.Width != replacement.Width || surface.Height != replacement.Height ||
                        surface.Format != replacement.Format)) continue;
                    if (!candidates.ContainsKey(surface.Pixels))
                        candidates.Add(surface.Pixels, (part.Material, surface));
                }

                SurfaceData chosen = null;
                int largest = 0, ties = 0, address = -1;
                foreach (var candidate in candidates.Values)
                {
                    int size = candidate.surface.Width * candidate.surface.Height;
                    if (size > largest)
                    {
                        largest = size; ties = 1; chosen = candidate.surface; address = candidate.address;
                    }
                    else if (size == largest) ties++;
                }
                BinaryData.Require(chosen != null, "No compatible visible texture target. Select another variant or target material.");
                BinaryData.Require(ties == 1, "Several equally sized texture groups match. Select an explicit target material.");
                targetPixels = chosen.Pixels;
                variantPixels = replacement?.Pixels;
                customImage = custom;
                report.textureTarget = MaterialId(address);
                report.textureStatus = "Applied to selected texture group (external material remaps take precedence)";
                if (custom && (long)custom.width * chosen.Height != (long)custom.height * chosen.Width)
                    archive.Warn("Custom texture aspect ratio differs from the source atlas.");
            }
            catch (Exception ex) when (ex is InvalidDataException || ex is IOException || ex is UnauthorizedAccessException)
            {
                report.textureStatus = "Embedded fallback: " + ex.Message;
                archive.Warn(report.textureStatus);
            }
        }

        private static string MaterialId(int address) => address < 0 ? "Default" : $"Material_{address:X}";

        private Material GetMaterial(int address)
        {
            if (materials.TryGetValue(address, out Material cached)) return cached;
            var src = archive.Materials[address];
            string id = MaterialId(address);
            Material external = options.ExternalMaterial(id);
            var tint = new Color(src.R / 255f, src.G / 255f, src.B / 255f, Mathf.Clamp01(src.Alpha));
            // All generated materials in this import use the same shader and
            // defaults. The decoder shares pixel arrays for identical texture
            // sources; only matching tint, texture and dimensions may merge.
            var key = (tint, src.Pixels, src.Pixels == null ? 0 : src.Width, src.Pixels == null ? 0 : src.Height);
            if (options.mergeEquivalentMaterials && equivalentMaterials.TryGetValue(key, out Material shared) &&
                (!external || external == shared))
            {
                materials.Add(address, shared);
                // Find canonical generated ID even when its effective material is external.
                materialIds[address] = equivalentMaterialIds[key];
                report.mergedMaterialSources++;
                return shared;
            }
            Shader shader = options.shaderOverride;
            if (!shader && GraphicsSettings.currentRenderPipeline)
                shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("HDRP/Lit");
            if (!shader) shader = Shader.Find("Standard") ?? Shader.Find("Unlit/Texture");
            if (!shader) throw new InvalidDataException("No supported shader found. Set Shader Override.");
            var material = new Material(shader) { name = id };
            foreach (string property in new[] { "_BaseColor", "_Color" })
                if (material.HasProperty(property)) material.SetColor(property, tint);
            if (src.Pixels != null)
            {
                if (!textures.TryGetValue(src.Pixels, out Texture2D image))
                {
                    image = new Texture2D(src.Width, src.Height, TextureFormat.RGBA32, true) { name = id + "_Texture" };
                    // The decoder supplies mip level zero only; Unity generates the remaining levels in Apply.
                    image.SetPixelData(ReferenceEquals(src.Pixels, targetPixels) && variantPixels != null ? variantPixels : src.Pixels, 0);
                    image.Apply(true, false);
                    ctx.AddObjectToAsset(image.name, image);
                    textures.Add(src.Pixels, image);
                    report.textures++;
                }
                if (ReferenceEquals(src.Pixels, targetPixels) && customImage) image = customImage;
                foreach (string property in new[] { "_BaseMap", "_BaseColorMap", "_MainTex" })
                    if (material.HasProperty(property)) material.SetTexture(property, image);
            }
            ctx.AddObjectToAsset(id, material);
            // Keep the generated material and texture sub-assets, even when the
            // renderer uses an external override. Their local asset IDs stay stable.
            if (external) report.remappedMaterials++;
            report.generatedMaterials++;
            Material effective = external ? external : material;
            materials.Add(address, effective);
            materialIds[address] = id;
            if (!equivalentMaterials.ContainsKey(key))
            {
                equivalentMaterials.Add(key, effective);
                equivalentMaterialIds.Add(key, id);
            }
            return effective;
        }
    }
}
