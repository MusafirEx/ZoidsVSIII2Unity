using System;
using System.IO;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace MusafirEx.ZoidsVSIII2Unity
{
    [ScriptedImporter(1, new[] { "zvsdat", "zvssc", "zvsmg" })]
    public sealed class ZoidsImporter : ScriptedImporter
    {
        [Tooltip("For voice scripts and missions. HSD archives contain their own layout information.")]
        public SourceOrder sourceOrder;
        [Min(0.000001f)] public float scale = 1;
        public bool mirrorX = true;
        public bool flipV = true;
        public bool reverseWinding = true;
        public bool importGeometry = true;
        public bool importTextures = true;
        public Shader shaderOverride;
        public bool importAnimations = true;
        public bool pairAnimationBank = true;
        [Range(1, 120)] public int framesPerSecond = 60;

        public override void OnImportAsset(AssetImportContext ctx)
        {
            string name = Path.GetFileNameWithoutExtension(ctx.assetPath);
            try
            {
                byte[] bytes = BinaryData.Load(ctx.assetPath);
                switch (Path.GetExtension(ctx.assetPath).ToLowerInvariant())
                {
                    case ".zvssc":
                        AddText(ctx, name, VoiceScripts.Read(bytes, sourceOrder));
                        return;
                    case ".zvsmg":
                        AddText(ctx, name, Mission.Read(bytes, sourceOrder));
                        return;
                }
                BinaryData.Require(scale > 0 && scale <= 100000 && framesPerSecond >= 1 && framesPerSecond <= 120,
                    "Scale or animation frame rate is out of range.");
                var archive = new HsdArchive(bytes);
                archive.Decode(importGeometry, importAnimations, importTextures);
                string bank = Path.ChangeExtension(ctx.assetPath, "zvsbank");
                bool paired = false;
                if (importAnimations && pairAnimationBank)
                {
                    ctx.DependsOnSourceAsset(bank);
                    if (File.Exists(bank))
                    {
                        try
                        {
                            archive.BindBank(new HsdArchive(BinaryData.Load(bank)));
                            paired = true;
                        }
                        catch (InvalidDataException ex) { archive.Warn("Bank skipped. " + ex.Message); }
                    }
                }
                new ModelBuilder(this, ctx, archive).Create(name, paired);
            }
            catch (Exception ex) when (ex is InvalidDataException || ex is IOException || ex is UnauthorizedAccessException)
            {
                ctx.LogImportError("ZoidsVSIII2Unity — " + ex.Message);
            }
        }

        private static void AddText(AssetImportContext ctx, string name, object records)
        {
            var text = new TextAsset(JsonUtility.ToJson(records, true)) { name = name };
            ctx.AddObjectToAsset("records", text);
            ctx.SetMainObject(text);
        }
    }
}
