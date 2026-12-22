using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace MusafirEx.ZoidsVSIII2Unity.Tests
{
    public sealed class ImporterTests
    {
        private string folder;

        [SetUp]
        public void CreateScratchFolder()
        {
            string guid = AssetDatabase.CreateFolder("Assets", "ZoidsImportTest_" + Guid.NewGuid().ToString("N"));
            folder = AssetDatabase.GUIDToAssetPath(guid);
            Assert.That(folder, Does.StartWith("Assets/ZoidsImportTest_"));
        }

        [TearDown]
        public void RemoveScratchFolder()
        {
            if (folder != null && folder.StartsWith("Assets/ZoidsImportTest_", StringComparison.Ordinal))
                AssetDatabase.DeleteAsset(folder);
        }

        private string Import(string file, byte[] bytes)
        {
            string path = folder + "/" + file;
            File.WriteAllBytes(path, bytes);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            return path;
        }

        [Test]
        public void TplVariantAndCustomPngKeepModelMaterialsAndAnimations()
        {
            AssetDatabase.CreateFolder(folder, "all_tex");
            string tpl = Import("all_tex/skin_B.tpl", Synthetic.RedTpl());
            var image = AssetDatabase.LoadAssetAtPath<Texture2D>(tpl);
            Assert.That(image, Is.Not.Null);
            Assert.That(image.GetPixel(0, 0).r, Is.EqualTo(1f).Within(.01f));

            string path = Import("skin.zvsdat", Convert.FromBase64String(Synthetic.GameCube));
            var assets = AssetDatabase.LoadAllAssetsAtPath(path);
            int materials = assets.OfType<Material>().Count(), clips = assets.OfType<AnimationClip>().Count();
            var importer = (ZoidsImporter)AssetImporter.GetAtPath(path);
            importer.textureSource = ZoidsTextureSource.TplVariant;
            importer.textureVariant = "B";
            importer.SaveAndReimport();
            assets = AssetDatabase.LoadAllAssetsAtPath(path);
            Assert.That(assets.OfType<Material>().Count(), Is.EqualTo(materials));
            Assert.That(assets.OfType<AnimationClip>().Count(), Is.EqualTo(clips));
            var pixel = assets.OfType<Texture2D>().Single().GetPixel(1, 0);
            Assert.That(pixel.r, Is.EqualTo(1f).Within(.01f));
            Assert.That(pixel.g, Is.EqualTo(0f).Within(.01f));
            Assert.That(pixel.b, Is.EqualTo(0f).Within(.01f));

            var png = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            png.SetPixels(new[] { Color.blue, Color.blue, Color.blue, Color.blue });
            png.Apply();
            string pngPath = Import("custom.png", png.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(png);
            importer = (ZoidsImporter)AssetImporter.GetAtPath(path);
            importer.textureSource = ZoidsTextureSource.CustomTexture;
            importer.customTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(pngPath);
            importer.SaveAndReimport();
            assets = AssetDatabase.LoadAllAssetsAtPath(path);
            Assert.That(assets.OfType<Material>().Count(), Is.EqualTo(materials));
            Assert.That(assets.OfType<AnimationClip>().Count(), Is.EqualTo(clips));
            Assert.That(assets.OfType<Material>().Any(m => m.GetTexturePropertyNames().Any(n =>
                m.GetTexture(n) && AssetDatabase.GetAssetPath(m.GetTexture(n)) == pngPath)), Is.True);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void BakesPositionReferenceAcrossSiblingBranches(bool pc)
        {
            string path = Import("linked.zvsdat", Synthetic.WithReference(pc));
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var clip = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().Single();
            var clone = UnityEngine.Object.Instantiate(prefab);
            try
            {
                var control = clone.transform.Find("Model_00/joint_0000/mtp_0_joint");
                var driven = clone.transform.Find("Model_00/joint_0000/joint_0002");
                Assert.That(driven, Is.Not.Null);
                Assert.That(driven.position.x, Is.EqualTo(control.position.x).Within(.001f), "Resolved prefab pose");
                clip.SampleAnimation(clone, .05f);
                Assert.That(driven.position.x, Is.EqualTo(control.position.x).Within(.001f));
                Assert.That(driven.position.x, Is.EqualTo(-5f).Within(.001f));
            }
            finally { UnityEngine.Object.DestroyImmediate(clone); }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void BakesTwoSegmentIKWithReachClamp(bool pc)
        {
            string path = Import("ik.zvsdat", Synthetic.WithIK(pc));
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var clip = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().Single();
            var clone = UnityEngine.Object.Instantiate(prefab);
            try
            {
                var control = clone.transform.Find("Model_00/joint_0000/mtp_0_joint");
                var first = clone.transform.Find("Model_00/joint_0000/joint_0002");
                var second = first.Find("joint_0003");
                var end = second.Find("joint_0004");
                Assert.That(Vector3.Distance(end.position, control.position), Is.LessThan(.001f), "Rest IK target");
                Assert.That(Vector3.Distance(first.position, second.position), Is.EqualTo(3).Within(.001f));
                Assert.That(Vector3.Distance(second.position, end.position), Is.EqualTo(4).Within(.001f));
                clip.SampleAnimation(clone, .05f);
                Assert.That(Vector3.Distance(end.position, control.position), Is.LessThan(.001f));
                Assert.That(Vector3.Distance(first.position, second.position), Is.EqualTo(3).Within(.001f));
                Assert.That(Vector3.Distance(second.position, end.position), Is.EqualTo(4).Within(.001f));
                clip.SampleAnimation(clone, .1f);
                Assert.That(Vector3.Distance(first.position, end.position), Is.EqualTo(7).Within(.001f));
            }
            finally { UnityEngine.Object.DestroyImmediate(clone); }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void AppliesSecondJointBendLimitToRestAndAnimation(bool pc)
        {
            string path = Import("limited_ik.zvsdat", Synthetic.WithIK(pc, true));
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var clip = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().Single();
            var clone = UnityEngine.Object.Instantiate(prefab);
            try
            {
                var first = clone.transform.Find("Model_00/joint_0000/joint_0002");
                var second = first.Find("joint_0003");
                var end = second.Find("joint_0004");
                Assert.That(Vector3.Distance(first.position, end.position), Is.EqualTo(7).Within(.001f));
                clip.SampleAnimation(clone, .05f);
                Assert.That(Vector3.Distance(first.position, end.position), Is.EqualTo(7).Within(.001f));
            }
            finally { UnityEngine.Object.DestroyImmediate(clone); }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void PreservesSourceEulerAcrossExpressionAndRotationLimit(bool pc)
        {
            string path = Import("rotation_expression.zvsdat", Synthetic.WithExpression(pc, true));
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var clip = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().Single();
            var clone = UnityEngine.Object.Instantiate(prefab);
            try
            {
                var driven = clone.transform.Find("Model_00/joint_0000/joint_0002");
                var expected = Quaternion.AngleAxis(-30, Vector3.up);
                Assert.That(Quaternion.Angle(driven.localRotation, expected), Is.LessThan(.05f));
                clip.SampleAnimation(clone, .05f);
                Assert.That(Quaternion.Angle(driven.localRotation, expected), Is.LessThan(.05f));
            }
            finally { UnityEngine.Object.DestroyImmediate(clone); }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void BakesExpressionScaleFromAnimatedInput(bool pc)
        {
            string path = Import("expression.zvsdat", Synthetic.WithExpression(pc));
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var clip = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().Single();
            var clone = UnityEngine.Object.Instantiate(prefab);
            try
            {
                var driven = clone.transform.Find("Model_00/joint_0000/joint_0002");
                Assert.That(driven.localScale.x, Is.EqualTo(4).Within(.001f), "Rest expression");
                clip.SampleAnimation(clone, .05f);
                Assert.That(driven.localScale.x, Is.EqualTo(10).Within(.001f));
            }
            finally { UnityEngine.Object.DestroyImmediate(clone); }
        }

        [TestCase(false, false)]
        [TestCase(true, false)]
        [TestCase(false, true)]
        [TestCase(true, true)]
        public void ImportsRigTextureAndClips(bool pc, bool nativeDat)
        {
            var bytes = Convert.FromBase64String(pc ? Synthetic.ZoidsPC : Synthetic.GameCube);
            Import(nativeDat ? "sample_b.dat" : "sample.zvsbank", bytes);
            string path = Import(nativeDat ? "sample.dat" : "sample.zvsdat", bytes);
            if (nativeDat)
            {
                string guid = AssetDatabase.AssetPathToGUID(path);
                var previous = Selection.activeObject;
                try
                {
                    Selection.activeObject = AssetDatabase.LoadMainAssetAtPath(path);
                    Assert.That(Selection.activeObject, Is.Not.Null);
                    Assert.That(EditorApplication.ExecuteMenuItem("Assets/ZoidsVSIII2Unity/Import Selected"), Is.True);
                }
                finally { Selection.activeObject = previous; }
                Assert.That(AssetDatabase.AssetPathToGUID(path), Is.EqualTo(guid));
                Assert.That(AssetDatabase.GetImporterOverride(path), Is.EqualTo(typeof(ZoidsImporter)));
                Assert.That(File.Exists(folder + "/sample.zvsdat"), Is.False);
                Assert.That(AssetImporter.GetAtPath(folder + "/sample_b.dat"), Is.Not.TypeOf<ZoidsImporter>());
            }
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.That(prefab, Is.Not.Null);
            var assets = AssetDatabase.LoadAllAssetsAtPath(path);
            Assert.That(assets.OfType<Mesh>().Count(), Is.EqualTo(2));
            Assert.That(assets.OfType<Texture2D>().Single().width, Is.EqualTo(2));
            Assert.That(assets.OfType<AnimationClip>().Count(), Is.EqualTo(2));
            var skin = prefab.GetComponentInChildren<SkinnedMeshRenderer>();
            Assert.That(skin.bones.Length, Is.EqualTo(2));
            Assert.That(skin.sharedMesh.boneWeights[0].weight0, Is.EqualTo(.75f).Within(.001f));
            var clone = UnityEngine.Object.Instantiate(prefab);
            try
            {
                var joint = clone.transform.Find("Model_00/joint_0000/mtp_0_joint");
                Assert.That(joint.localPosition.x, Is.EqualTo(-2f));
                foreach (var clip in assets.OfType<AnimationClip>())
                {
                    Assert.That(clip.length, Is.EqualTo(.1f).Within(.0001f));
                    clip.SampleAnimation(clone, .05f);
                    Assert.That(joint.localPosition.x, Is.EqualTo(-5f).Within(.001f));
                    Assert.That(Quaternion.Angle(joint.localRotation, Quaternion.AngleAxis(-45, Vector3.forward)),
                        Is.LessThan(.1f));
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(clone); }

            var importer = (ZoidsImporter)AssetImporter.GetAtPath(path);
            importer.scale = .25f;
            importer.pairAnimationBank = false;
            importer.SaveAndReimport();
            var scaled = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.That(scaled.transform.Find("Model_00/joint_0000/mtp_0_joint").localPosition.x, Is.EqualTo(-.5f));
            Assert.That(AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().Count(), Is.EqualTo(1));
        }

        // Duplicate the synthetic draw descriptor and material descriptor, but
        // reference the same texture and polygon chain. No retail data is used.
        private static byte[] DuplicateMaterialFixture(bool hidden)
        {
            byte[] source = Convert.FromBase64String(Synthetic.GameCube);
            int Read(int at) => (source[at] << 24) | (source[at + 1] << 16) | (source[at + 2] << 8) | source[at + 3];
            int size = Read(4), count = Read(8);
            const int draw = 168, child = 64, extra = 40;
            int originalMaterial = Read(32 + draw + 8);
            int newDraw = size, newMaterial = size + 16;
            var bytes = new byte[source.Length + extra + 16];
            void Put(int at, int value)
            {
                for (int i = 0; i < 4; i++) bytes[at + i] = (byte)(value >> (24 - i * 8));
            }
            Array.Copy(source, 0, bytes, 0, 32 + size);
            Array.Copy(source, 32 + draw, bytes, 32 + newDraw, 16);
            Array.Copy(source, 32 + originalMaterial, bytes, 32 + newMaterial, 24);
            Array.Copy(source, 32 + size, bytes, 32 + size + extra, count * 4);
            Array.Copy(source, 32 + size + count * 4, bytes, 32 + size + extra + (count + 4) * 4, source.Length - (32 + size + count * 4));
            Put(32 + draw + 4, newDraw);
            Put(32 + newDraw + 8, newMaterial);
            int[] relocations = { draw + 4, newDraw + 8, newDraw + 12, newMaterial + 8 };
            for (int i = 0; i < relocations.Length; i++) Put(32 + size + extra + (count + i) * 4, relocations[i]);
            Put(0, bytes.Length); Put(4, size + extra); Put(8, count + 4);
            if (hidden) Put(32 + child + 4, Read(32 + child + 4) | 0x10);
            return bytes;
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ReadsSliderRecordAndMotionTables(bool pc)
        {
            var bytes = new byte[0x752];
            void Word(int offset, int value)
            {
                bytes[offset + (pc ? 0 : 1)] = (byte)value;
                bytes[offset + (pc ? 1 : 0)] = (byte)(value >> 8);
            }
            Word(0, 30);
            bytes[2] = 2;
            bytes[3] = 1;
            Word(4, -45);
            Word(6, 90);
            Word(0x142, 17);
            bytes[0x2D2] = 8;
            bytes[0x39A] = 2;
            Word(0x702, 18);
            var r = SliderRecords.Read(bytes, pc ? SourceOrder.ZoidsPC : SourceOrder.GameCube, "test", null);
            Assert.That(r.decoded, Is.True);
            Assert.That(r.sliders[0].min, Is.EqualTo(-45));
            Assert.That(r.sliders[0].max, Is.EqualTo(90));
            Assert.That(r.sliders[0].joint, Is.EqualTo(2));
            Assert.That(r.motionIndices[0], Is.EqualTo(17));
            Assert.That(r.motionFlags[0], Is.EqualTo(8));
            Assert.That(r.secondaryFlags[0], Is.EqualTo(2));
            Assert.That(r.frontBaseRate, Is.EqualTo(18));
            Assert.That(r.vs3Tail.Length, Is.EqualTo(64));
            Assert.That(SliderRecords.Read(bytes, SourceOrder.Auto, "test", null).decoded, Is.False);
        }

        [Test]
        public void DecodesTxtWhitespaceAndNullSeparators()
        {
            byte[] text = { 0x20, 0x41, 0, 0x42, 0x0d, 0x0a, 0x20 };
            Assert.That(TextRecords.Decode(text, TxtEncoding.Auto, out _), Is.EqualTo(" A\0B\r\n "));
            Assert.That(TextRecords.Decode(text, TxtEncoding.CP932, out _), Is.EqualTo(" A\0B\r\n "));
            Assert.That(TextRecords.Display("A\0B"), Is.EqualTo("A\\x00B"));
            byte[] jp = { 0x83, 0x65, 0x83, 0x58, 0x83, 0x67, 0x20 };
            string decoded = TextRecords.Decode(jp, TxtEncoding.Auto, out string status);
            if (!status.Contains("unavailable")) Assert.That(decoded, Is.EqualTo("\u30c6\u30b9\u30c8 "));
        }

        [Test]
        public void EquivalentMaterialsShareOneAssetAndCanBeSeparated()
        {
            string path = Import("duplicate.zvsdat", DuplicateMaterialFixture(false));
            Assert.That(AssetDatabase.LoadAllAssetsAtPath(path).OfType<Mesh>().Count(), Is.EqualTo(4));
            Assert.That(AssetDatabase.LoadAllAssetsAtPath(path).OfType<Material>().Count(), Is.EqualTo(1));
            var importer = (ZoidsImporter)AssetImporter.GetAtPath(path);
            importer.mergeEquivalentMaterials = false;
            importer.SaveAndReimport();
            Assert.That(AssetDatabase.LoadAllAssetsAtPath(path).OfType<Material>().Count(), Is.EqualTo(2));
        }

        [Test]
        public void HiddenMaterialsAreOptionalWithoutRemovingGeometry()
        {
            string path = Import("hidden.zvsdat", DuplicateMaterialFixture(true));
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.That(prefab.GetComponentsInChildren<Renderer>(true).Length, Is.EqualTo(4));
            Assert.That(prefab.GetComponentsInChildren<Renderer>(true).All(r => !r.enabled), Is.True);
            Assert.That(AssetDatabase.LoadAllAssetsAtPath(path).OfType<Material>().Count(), Is.Zero);
            var importer = (ZoidsImporter)AssetImporter.GetAtPath(path);
            importer.importHiddenMaterials = true;
            importer.SaveAndReimport();
            Assert.That(AssetDatabase.LoadAllAssetsAtPath(path).OfType<Material>().Count(), Is.EqualTo(1));
        }

        [Test]
        public void ExtractedMaterialsAreIndependentAndRemapsSurviveReimport()
        {
            string path = Import("materials.zvsdat", Convert.FromBase64String(Synthetic.GameCube));
            var generated = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Material>().ToArray();
            Assert.That(generated.Length, Is.GreaterThan(0));
            var importer = (ZoidsImporter)AssetImporter.GetAtPath(path);
            var settings = new SerializedObject(importer);
            var remaps = settings.FindProperty("materialRemaps");
            remaps.arraySize = generated.Length;
            for (int i = 0; i < generated.Length; i++)
            {
                Material external = ImportMenu.ExtractMaterial(path, generated[i], out bool created);
                Assert.That(created, Is.True);
                Assert.That(AssetDatabase.GetAssetPath(external), Does.EndWith(".mat"));
                foreach (string property in external.GetTexturePropertyNames())
                {
                    Texture texture = external.GetTexture(property);
                    if (texture && AssetDatabase.GetAssetPath(texture) != "")
                        Assert.That(AssetDatabase.GetAssetPath(texture), Is.Not.EqualTo(path));
                }
                external.enableInstancing = true;
                EditorUtility.SetDirty(external);
                AssetDatabase.SaveAssets();
                Assert.That(ImportMenu.ExtractMaterial(path, generated[i], out bool createdAgain), Is.EqualTo(external));
                Assert.That(createdAgain, Is.False);
                var entry = remaps.GetArrayElementAtIndex(i);
                entry.FindPropertyRelative("source").stringValue = generated[i].name;
                entry.FindPropertyRelative("material").objectReferenceValue = external;
            }
            settings.ApplyModifiedPropertiesWithoutUndo();
            importer.SaveAndReimport();
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var applied = prefab.GetComponentsInChildren<Renderer>(true).Select(r => r.sharedMaterial).Where(m => m).ToArray();
            Assert.That(applied.Length, Is.GreaterThan(0));
            foreach (var material in applied)
            {
                Assert.That(AssetDatabase.GetAssetPath(material), Does.EndWith(".mat"));
                Assert.That(material.enableInstancing, Is.True);
            }
            Assert.That(AssetDatabase.LoadAllAssetsAtPath(path).OfType<Material>().Count(), Is.EqualTo(generated.Length));
            importer = (ZoidsImporter)AssetImporter.GetAtPath(path);
            settings = new SerializedObject(importer);
            settings.FindProperty("materialRemaps").ClearArray();
            settings.ApplyModifiedPropertiesWithoutUndo();
            importer.SaveAndReimport();
            prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            foreach (var renderer in prefab.GetComponentsInChildren<Renderer>(true))
                if (renderer.sharedMaterial) Assert.That(AssetDatabase.GetAssetPath(renderer.sharedMaterial), Is.EqualTo(path));
        }

        [Test]
        public void AutoAssignsOriginalDatAndSkipsBankAndUnrelatedDat()
        {
            var bytes = Convert.FromBase64String(Synthetic.GameCube);
            string bank = Import("automatic_b.dat", bytes);
            string unrelated = Import("unrelated.dat", new byte[64]);
            string model = Import("automatic.dat", bytes);
            string guid = AssetDatabase.AssetPathToGUID(model);

            Assert.That(DatAutoImporter.TryAssign(bank), Is.False);
            Assert.That(DatAutoImporter.TryAssign(unrelated), Is.False);
            Assert.That(DatAutoImporter.TryAssign(model), Is.True);
            Assert.That(AssetDatabase.AssetPathToGUID(model), Is.EqualTo(guid));
            Assert.That(AssetDatabase.LoadAssetAtPath<GameObject>(model), Is.Not.Null);
            Assert.That(AssetDatabase.LoadAllAssetsAtPath(model).OfType<AnimationClip>().Count(), Is.EqualTo(2));
            Assert.That(DatAutoImporter.TryAssign(model), Is.False);
            Assert.That(AssetDatabase.GetImporterOverride(bank), Is.Null);
            Assert.That(AssetDatabase.GetImporterOverride(unrelated), Is.Null);
        }

        [Test]
        public void OversizedClipDoesNotExhaustBudgetForLaterSmallClip()
        {
            string path = Import("budget.zvsdat", Convert.FromBase64String(Synthetic.GameCube));
            var importer = (ZoidsImporter)AssetImporter.GetAtPath(path);
            var root = AssetDatabase.LoadAssetAtPath<GameObject>(path).transform;
            var builder = new ClipBuilder(importer, 6);
            var model = new Model();
            model.Joints.Add(new Joint());
            var tracks = new Track[11];
            tracks[5] = new Track();
            tracks[5].Keys.Add(new MotionKey { Frame = 0, Mode = 2, Value = 0 });
            tracks[5].Keys.Add(new MotionKey { Frame = 1, Mode = 2, Value = 1 });
            var large = new Motion { End = 10 };
            large.Tracks.Add(0, tracks);
            var small = new Motion { End = 1 };
            small.Tracks.Add(0, tracks);
            Assert.Throws<InvalidDataException>(() => builder.Build("large", root, new[] { root }, model, large));
            var clip = builder.Build("small", root, new[] { root }, model, small);
            try
            {
                Assert.That(AnimationUtility.GetCurveBindings(clip).Length, Is.EqualTo(3));
                Assert.That(clip.length, Is.EqualTo(1f / importer.framesPerSecond).Within(.00001f));
            }
            finally { UnityEngine.Object.DestroyImmediate(clip); }
        }

        [Test]
        public void PlaybackAuditDistinguishesMotionFromConstantPose()
        {
            var root = new GameObject("Audit");
            var mesh = new Mesh { vertices = new[] { Vector3.zero, Vector3.right, Vector3.up }, triangles = new[] { 0, 1, 2 } };
            root.AddComponent<MeshFilter>().sharedMesh = mesh;
            root.AddComponent<MeshRenderer>();
            var motion = new AnimationClip();
            var pose = new AnimationClip();
            try
            {
                AnimationUtility.SetEditorCurve(motion, EditorCurveBinding.FloatCurve("", typeof(Transform), "m_LocalPosition.x"), AnimationCurve.Linear(0, 0, 1, 2));
                AnimationUtility.SetEditorCurve(pose, EditorCurveBinding.FloatCurve("", typeof(Transform), "m_LocalPosition.x"), AnimationCurve.Linear(0, 5, 1, 5));
                using var audit = new PlaybackAudit(root);
                Assert.That(audit.Sample(motion), Is.EqualTo(1));
                Assert.That(audit.MovingRenderers, Is.EqualTo(1));
                Assert.That(audit.Sample(pose), Is.EqualTo(0));
                Assert.That(audit.MovingRenderers, Is.EqualTo(0));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(motion);
                UnityEngine.Object.DestroyImmediate(pose);
                UnityEngine.Object.DestroyImmediate(root);
                UnityEngine.Object.DestroyImmediate(mesh);
            }
        }

        [TestCase(SourceOrder.GameCube)]
        [TestCase(SourceOrder.ZoidsPC)]
        public void ReadsPrmWordsWithoutGuessingUnknownTail(SourceOrder order)
        {
            var bytes = new byte[0x350];
            void Put(int offset, int value)
            {
                for (int i = 0; i < 4; i++)
                    bytes[offset + i] = (byte)(value >> (8 * (order == SourceOrder.ZoidsPC ? i : 3 - i)));
            }
            Put(0xBC, 1234);
            Put(0xE8, 0x3FC00000);
            Put(0x194, 3);
            Put(0x33C, -17);
            bytes[0x320] = 0xAB;
            var decoded = PrmParameters.Read(bytes, order);
            Assert.That(decoded.words.Single(w => w.offset == 0xBC).integer, Is.EqualTo(1234));
            Assert.That(decoded.words.Single(w => w.offset == 0xE8).floatText, Is.EqualTo("1.5"));
            Assert.That(decoded.words.Single(w => w.offset == 0x194).integer, Is.EqualTo(3));
            Assert.That(decoded.words.Single(w => w.offset == 0x33C).integer, Is.EqualTo(-17));
            Assert.That(decoded.words.Any(w => w.offset == 0x320), Is.False);
            Assert.That(decoded.rawHex.Substring(0x320 * 2, 2), Is.EqualTo("AB"));
            Assert.That(PrmParameters.Read(bytes, SourceOrder.Auto).decoded, Is.False);
            Assert.Throws<InvalidDataException>(() => PrmParameters.Read(new byte[16], order));
        }

        [Test]
        public void PrmUsesSiblingOrderAndRetainsNativeExtension()
        {
            string guid = AssetDatabase.CreateFolder(folder, "zoid");
            string path = AssetDatabase.GUIDToAssetPath(guid) + "/sample";
            File.WriteAllBytes(path + ".dat", Convert.FromBase64String(Synthetic.ZoidsPC));
            var bytes = new byte[0x340];
            bytes[0xBC] = 0x34; bytes[0xBD] = 0x12;
            File.WriteAllBytes(path + ".prm", bytes);
            AssetDatabase.ImportAsset(path + ".dat", ImportAssetOptions.ForceSynchronousImport);
            AssetDatabase.ImportAsset(path + ".prm", ImportAssetOptions.ForceSynchronousImport);
            DatAutoImporter.TryAssign(path + ".prm");
            var asset = AssetDatabase.LoadAssetAtPath<TextAsset>(path + ".prm");
            Assert.That(asset, Is.Not.Null);
            var report = JsonUtility.FromJson<PrmParameters>(asset.text);
            Assert.That(report.layout, Is.EqualTo("ZoidsPC"));
            Assert.That(report.words.Single(w => w.offset == 0xBC).integer, Is.EqualTo(0x1234));
            Assert.That(File.ReadAllBytes(path + ".prm"), Is.EqualTo(bytes));
        }

        [Test]
        public void ReadsShiftJisCatalogNamesAndNormalizesFullWidthLatin()
        {
            var record = new byte[PrmCatalog.RecordSize];
            // CP932 for the synthetic Japanese test label and full-width TEST.
            byte[] primary = { 0x83, 0x65, 0x83, 0x58, 0x83, 0x67 };
            byte[] alternate = { 0x82, 0x73, 0x82, 0x64, 0x82, 0x72, 0x82, 0x73 };
            Array.Copy(primary, 0, record, 0, primary.Length);
            Array.Copy(alternate, 0, record, 0x1F, alternate.Length);
            var text = PrmCatalog.ReadRecord(record);
            StringAssert.StartsWith("836583588367", text.nameHex);
            StringAssert.StartsWith("8273826482728273", text.englishHex);
            if (text.encodingStatus.Contains("unavailable")) Assert.Ignore("CP932 not installed on this runtime; raw bytes retained.");
            Assert.That(text.name, Is.EqualTo("\u30C6\u30B9\u30C8"));
            Assert.That(text.english, Is.EqualTo("TEST"));
        }

        [Test]
        public void ReservedIdMarkerRequiresNoModelCode()
        {
            var record = new byte[PrmCatalog.RecordSize];
            byte[] marker = { 0x81, 0xA1, 0x8C, 0x87, 0x94, 0xD4, 0x81, 0xA1 };
            Array.Copy(marker, record, marker.Length);
            Assert.That(PrmCatalog.ReadRecord(record).unusedSlot, Is.True);
            record[0x48] = (byte)'a';
            Assert.That(PrmCatalog.ReadRecord(record).unusedSlot, Is.False);
            record[0x48] = 0;
            record[8] = (byte)'X';
            Assert.That(PrmCatalog.ReadRecord(record).unusedSlot, Is.False);
            Assert.That(PrmCatalog.ReadRecord(new byte[PrmCatalog.RecordSize]).unusedSlot, Is.False);
        }

        [Test]
        public void IdpUsesCatalogRecordIndexAndMatchingModel()
        {
            string etc = AssetDatabase.GUIDToAssetPath(AssetDatabase.CreateFolder(folder, "etc"));
            string zoid = AssetDatabase.GUIDToAssetPath(AssetDatabase.CreateFolder(folder, "zoid"));
            string idp = AssetDatabase.GUIDToAssetPath(AssetDatabase.CreateFolder(zoid, "IDP"));
            var catalog = new byte[PrmCatalog.RecordSize * 2];
            var name = System.Text.Encoding.ASCII.GetBytes("SYNTHETIC TEST");
            var code = System.Text.Encoding.ASCII.GetBytes("sample");
            Array.Copy(name, 0, catalog, PrmCatalog.RecordSize + 0x1F, name.Length);
            Array.Copy(code, 0, catalog, PrmCatalog.RecordSize + 0x48, code.Length);
            File.WriteAllBytes(etc + "/n_zoid.dat", catalog);
            File.WriteAllBytes(zoid + "/sample.dat", Convert.FromBase64String(Synthetic.ZoidsPC));
            string path = idp + "/zoid_001.prm";
            File.WriteAllBytes(path, new byte[0x750]);
            AssetDatabase.ImportAsset(etc + "/n_zoid.dat", ImportAssetOptions.ForceSynchronousImport);
            AssetDatabase.ImportAsset(zoid + "/sample.dat", ImportAssetOptions.ForceSynchronousImport);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            DatAutoImporter.TryAssign(path);
            var asset = AssetDatabase.LoadAssetAtPath<TextAsset>(path);
            Assert.That(asset, Is.Not.Null);
            var data = JsonUtility.FromJson<PrmParameters>(asset.text);
            Assert.That(data.idpId, Is.EqualTo(1));
            Assert.That(data.catalogName, Is.EqualTo("SYNTHETIC TEST"));
            Assert.That(data.catalogModel, Is.EqualTo("sample"));
            Assert.That(data.catalogModelPath, Is.EqualTo(zoid + "/sample.dat"));
            Assert.That(data.layout, Is.EqualTo("ZoidsPC"));
        }

        [Test]
        public void ImportsRecordAssets()
        {
            var voice = new byte[] { 0,0,0,1, 0,0,0,8, 1,2,0,29, 1,2,3,255 };
            string path = Import("pilot.zvssc", voice);
            Assert.That(AssetDatabase.LoadAssetAtPath<TextAsset>(path).text, Does.Contain("Pilot"));
            var mission = new byte[0x3300];
            mission[0x2ad7] = 42;
            path = Import("mission.zvsmg", mission);
            Assert.That(AssetDatabase.LoadAssetAtPath<TextAsset>(path).text, Does.Contain("42"));
        }
    }
}
