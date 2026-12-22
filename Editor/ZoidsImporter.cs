using System;
using System.IO;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace MusafirEx.ZoidsVSIII2Unity
{
    public enum ZoidsTextureSource { Embedded, TplVariant, CustomTexture }
    public enum EnvelopeSpaceMode { HsdModelNode, Legacy, AllBindSpace }

    [Serializable]
    public sealed class ZoidsMaterialRemap
    {
        public string source;
        public Material material;
    }

    [ScriptedImporter(14, new[] { "zvsdat", "zvssc", "zvsmg" }, new[] { "dat", "sc", "mg", "prm" })]
    public sealed class ZoidsImporter : ScriptedImporter
    {
        [Tooltip("For voice scripts, missions and PRM parameters. HSD archives contain their own layout information.")]
        public SourceOrder sourceOrder;
        [Min(0.000001f)] public float scale = 1;
        public bool mirrorX = true;
        public bool flipV = true;
        public bool reverseWinding = true;
        public bool importGeometry = true;
        [Tooltip("HSD Model Node applies the envelope owner-to-skeleton matrix. Legacy reproduces preview.11; All Bind Space is a diagnostic override for archives whose single-weight vertices are already in bind coordinates.")]
        public EnvelopeSpaceMode envelopeSpace = EnvelopeSpaceMode.HsdModelNode;
        [Tooltip("Resolve the original target, IK and expression constraints before building the prefab and its meshes.")]
        public bool resolveRestPose = true;
        public bool importTextures = true;
        public ZoidsTextureSource textureSource = ZoidsTextureSource.Embedded;
        public string textureVariant = "A";
        public Texture2D customTexture;
        [Tooltip("Empty selects the largest unique visible texture group. Otherwise enter an original material ID.")]
        public string textureTarget = "";
        [Tooltip("Share materials with identical generated tint and texture. Explicit different external remaps remain separate.")]
        public bool mergeEquivalentMaterials = true;
        [Tooltip("Generate materials for source-hidden renderers, such as collision proxies. Hidden meshes and bones are retained even when disabled.")]
        public bool importHiddenMaterials = false;
        public Shader shaderOverride;
        [SerializeField] private ZoidsMaterialRemap[] materialRemaps = Array.Empty<ZoidsMaterialRemap>();

        internal Material ExternalMaterial(string source)
        {
            if (materialRemaps != null)
                foreach (var remap in materialRemaps)
                    if (remap != null && remap.source == source && remap.material)
                        return remap.material;
            return null;
        }
        public bool importAnimations = true;
        public bool pairAnimationBank = true;
        [Tooltip("Bake supported cross-joint position, aim and orientation references into AnimationClips.")]
        public bool bakeJointReferences = true;
        [Tooltip("Bake supported one/two-segment IK chains using descriptor lengths, target and pole links.")]
        public bool bakeIKChains = true;
        [Tooltip("Bake bounded deterministic RObj bytecode expressions into transform curves.")]
        public bool bakeExpressions = true;
        [Range(1, 120)] public int framesPerSecond = 60;

        internal static bool IsModelPath(string path)
        {
            string extension = Path.GetExtension(path ?? "");
            return extension.Equals(".dat", StringComparison.OrdinalIgnoreCase) ||
                extension.Equals(".zvsdat", StringComparison.OrdinalIgnoreCase);
        }

        public override void OnImportAsset(AssetImportContext ctx)
        {
            string name = Path.GetFileNameWithoutExtension(ctx.assetPath);
            try
            {
                byte[] bytes = BinaryData.Load(ctx.assetPath);
                switch (Path.GetExtension(ctx.assetPath).ToLowerInvariant())
                {
                    case ".prm":
                        SourceOrder order = sourceOrder;
                        string evidence = order == SourceOrder.Auto ? "No verified model; choose Source Order." : "Explicit Source Order";
                        string modelPath = Path.ChangeExtension(ctx.assetPath, ".dat");
                        string catalogPath = null, catalogName = null, catalogModel = null, catalogStatus = null;
                        PrmCatalog.CatalogText catalogEntry = null;
                        bool idp = PrmCatalog.TryId(ctx.assetPath, out int id);
                        if (idp)
                        {
                            catalogPath = PrmCatalog.CatalogPath(ctx.assetPath);
                            ctx.DependsOnSourceAsset(catalogPath);
                            modelPath = null;
                            if (PrmCatalog.TryRead(catalogPath, id, out catalogEntry, out catalogStatus))
                            {
                                catalogName = string.IsNullOrEmpty(catalogEntry.english) ? catalogEntry.name : catalogEntry.english;
                                catalogModel = catalogEntry.model;
                                modelPath = PrmCatalog.ModelPath(ctx.assetPath, catalogModel);
                            }
                        }
                        if (order == SourceOrder.Auto && !string.IsNullOrEmpty(modelPath))
                        {
                            ctx.DependsOnSourceAsset(modelPath);
                            order = PrmParameters.ModelOrder(modelPath);
                            if (order != SourceOrder.Auto) evidence = "Inferred from " + modelPath;
                        }
                        if (order == SourceOrder.Auto && catalogEntry != null && catalogEntry.unusedSlot)
                            evidence = "Unused catalog slot: no model assigned to infer byte order. Raw bytes retained; explicit Source Order is available.";
                        var parameterData = PrmParameters.Read(bytes, order, evidence);
                        if (idp)
                        {
                            parameterData.idpId = id;
                            parameterData.catalogPath = catalogPath;
                            parameterData.catalogName = catalogName;
                            parameterData.catalogModel = catalogModel;
                            parameterData.catalogModelPath = modelPath;
                            parameterData.catalogStatus = catalogStatus;
                            if (catalogEntry != null)
                            {
                                parameterData.catalogUnusedSlot = catalogEntry.unusedSlot;
                                parameterData.catalogPrimaryName = catalogEntry.name;
                                parameterData.catalogAlternateName = catalogEntry.english;
                                parameterData.catalogPrimaryHex = catalogEntry.nameHex;
                                parameterData.catalogAlternateHex = catalogEntry.englishHex;
                                parameterData.catalogEncoding = catalogEntry.encodingStatus;
                            }
                        }
                        AddText(ctx, name, parameterData);
                        return;
                    case ".sc":
                    case ".zvssc":
                        AddText(ctx, name, VoiceScripts.Read(bytes, sourceOrder));
                        return;
                    case ".mg":
                    case ".zvsmg":
                        AddText(ctx, name, Mission.Read(bytes, sourceOrder));
                        return;
                }
                BinaryData.Require(scale > 0 && scale <= 100000 && framesPerSecond >= 1 && framesPerSecond <= 120,
                    "Scale or animation frame rate is out of range.");
                if (Path.GetExtension(ctx.assetPath).Equals(".dat", StringComparison.OrdinalIgnoreCase) &&
                    name.EndsWith("_b", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Select the base model DAT, not its animation bank.");
                var archive = new HsdArchive(bytes);
                archive.Decode(importGeometry, importAnimations, importTextures);
                string bank = Path.ChangeExtension(ctx.assetPath, "zvsbank");
                if (Path.GetExtension(ctx.assetPath).Equals(".dat", StringComparison.OrdinalIgnoreCase))
                {
                    string directory = Path.GetDirectoryName(ctx.assetPath).Replace('\\', '/');
                    bank = directory + "/" + name + "_b.dat";
                    string variant = Path.GetFileName(directory);
                    if (!File.Exists(bank) && (variant.Equals("low", StringComparison.OrdinalIgnoreCase) ||
                        variant.Equals("HG", StringComparison.OrdinalIgnoreCase)))
                    {
                        ctx.DependsOnSourceAsset(bank);
                        bank = Path.GetDirectoryName(directory).Replace('\\', '/') + "/" + name + "_b.dat";
                    }
                }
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
                new ModelBuilder(this, ctx, archive).Create(name, paired, bank, File.Exists(bank));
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
