using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace MusafirEx.ZoidsVSIII2Unity
{
    [CustomEditor(typeof(ZoidsImporter))]
    internal sealed class ZoidsInspector : ScriptedImporterEditor
    {
        private static readonly string[] Tabs = { "Model", "Rig", "Animation", "Material" };
        private const int PageSize = 12;
        private int tab;
        private TextAsset current;
        private VoiceScripts voice;
        private Mission mission;
        private PrmParameters prm;
        private int prmPage, prmGroup;
        private static readonly string[] PrmGroups = { "Movement / animation", "Ground modes", "Action parameters", "Camera mounts", "VS III extension", "Raw / unknown" };
        private int script;
        private bool details, reportExpanded, meshesExpanded, bonesExpanded;
        private string boneFilter = "", clipFilter = "";
        private int bonePage, clipPage, meshPage, materialPage, remapPage;
        private InspectionReport report;

        [System.Serializable]
        private sealed class InspectionReport
        {
            public string layout, bankPath, envelopeSpace;
            public string textureSource, textureStatus, texturePath, textureTarget;
            public bool paired, bankAvailable;
            public int models, joints, meshes, triangles, textures, animations;
            public int embeddedAnimations, bankAnimations, ikChains, ikCoveredJoints;
            public int restPoseChangedJoints, inverseBindSamples;
            public int envelopeOwnerSpaceParts, envelopeRootParts, envelopeFallbackParts, remappedMaterials;
            public int generatedMaterials, mergedMaterialSources, hiddenMaterialSlotsSkipped, visibleRenderers, materialSourceCount;
            public string[] warnings;
        }

        private void Field(string name) => EditorGUILayout.PropertyField(serializedObject.FindProperty(name));
        private bool Enabled(string name) => serializedObject.FindProperty(name).boolValue;

        public override void OnInspectorGUI()
        {
            var importer = (ZoidsImporter)target;
            string path = importer.assetPath, ext = Path.GetExtension(path).ToLowerInvariant();
            bool isModel = ZoidsImporter.IsModelPath(path);
            serializedObject.Update();
            if (isModel)
            {
                tab = GUILayout.Toolbar(tab, Tabs, GUILayout.Height(24));
                EditorGUILayout.Space();
                DrawModelSettings();
                if (tab == 3)
                {
                    TextureSettings(path);
                    MaterialRemaps(path);
                }
            }
            else Field("sourceOrder");

            serializedObject.ApplyModifiedProperties();
            ApplyRevertGUI();
            if (!target) return;

            var assets = AssetDatabase.LoadAllAssetsAtPath(path);
            var data = isModel
                ? assets.OfType<TextAsset>().FirstOrDefault(a => a.name.EndsWith("_ImportReport", System.StringComparison.Ordinal))
                : assets.OfType<TextAsset>().FirstOrDefault();
            if (current != data)
            {
                current = data;
                script = 0;
                prmPage = prmGroup = 0;
                prm = data && ext == ".prm" ? JsonUtility.FromJson<PrmParameters>(data.text) : null;
                bonePage = clipPage = meshPage = materialPage = remapPage = 0;
                voice = data && (ext == ".zvssc" || ext == ".sc") ? JsonUtility.FromJson<VoiceScripts>(data.text) : null;
                mission = data && (ext == ".zvsmg" || ext == ".mg") ? JsonUtility.FromJson<Mission>(data.text) : null;
                report = data && isModel ? JsonUtility.FromJson<InspectionReport>(data.text) : null;
            }
            EditorGUILayout.Space();
            if (isModel)
            {
                var root = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (!root)
                    EditorGUILayout.HelpBox("No imported model is available. Apply settings or check the Console for import errors.", MessageType.Info);
                else
                {
                    EditorGUILayout.LabelField("Imported result", EditorStyles.boldLabel);
                    switch (tab)
                    {
                        case 0: ModelView(path, root, assets); break;
                        case 1: RigView(root); break;
                        case 2: AnimationView(path, assets); break;
                        case 3: MaterialView(assets); if (GUILayout.Button("Preview Model and Animations")) ZoidsPreview.Open(path); break;
                    }
                    EditorGUILayout.Space();
                    if (GUILayout.Button("Audit Model and Animation Bindings")) ImportMenu.Audit(path);
                }
                if (data)
                {
                    reportExpanded = EditorGUILayout.Foldout(reportExpanded, "Import report", true);
                    if (reportExpanded) EditorGUILayout.HelpBox(data.text, MessageType.None);
                    if (GUILayout.Button("Copy Import Report")) EditorGUIUtility.systemCopyBuffer = data.text;
                }
            }
            else if (data)
            {
                if (prm != null) PrmView();
                else if (voice != null) Voice();
                else if (mission != null) MissionView();
                if (GUILayout.Button("Copy JSON")) EditorGUIUtility.systemCopyBuffer = data.text;
            }
        }

        private void DrawModelSettings()
        {
            switch (tab)
            {
                case 0:
                    Field("scale");
                    Field("mirrorX");
                    Field("importGeometry");
                    using (new EditorGUI.DisabledScope(!Enabled("importGeometry")))
                    {
                        Field("reverseWinding");
                        Field("flipV");
                    }
                    break;
                case 1:
                    Field("resolveRestPose");
                    Field("envelopeSpace");
                    using (new EditorGUI.DisabledScope(!Enabled("resolveRestPose") &&
                        !(Enabled("importAnimations") && Enabled("bakeJointReferences"))))
                    {
                        Field("bakeIKChains");
                        Field("bakeExpressions");
                    }
                    EditorGUILayout.HelpBox("Original joint hierarchy and transform animation. IK, expressions and envelope-space settings affect the imported rig; Avatar retargeting is not provided.", MessageType.Info);
                    break;
                case 2:
                    Field("importAnimations");
                    using (new EditorGUI.DisabledScope(!Enabled("importAnimations")))
                    {
                        Field("framesPerSecond");
                        Field("pairAnimationBank");
                        Field("bakeJointReferences");
                    }
                    break;
                case 3:
                    using (new EditorGUI.DisabledScope(!Enabled("importGeometry")))
                    {
                        Field("importTextures");
                        Field("shaderOverride");
                        Field("mergeEquivalentMaterials");
                        Field("importHiddenMaterials");
                    }
                    if (!Enabled("importGeometry"))
                        EditorGUILayout.HelpBox("Enable Import Geometry in Model to generate meshes and their materials.", MessageType.Info);
                    break;
            }
        }

        private static void ReadOnlyObject(string label, Object value, System.Type type)
        {
            using (new EditorGUI.DisabledScope(true))
                EditorGUILayout.ObjectField(label, value, type, false);
        }

        private static void AssetRow(Object asset, System.Type type)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(true))
                    EditorGUILayout.ObjectField(asset, type, false);
                if (GUILayout.Button("Ping", GUILayout.Width(45))) EditorGUIUtility.PingObject(asset);
            }
        }

        private static void PageControls(ref int page, int count)
        {
            int pages = Mathf.Max(1, (count + PageSize - 1) / PageSize);
            page = Mathf.Clamp(page, 0, pages - 1);
            if (pages == 1) return;
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(page == 0))
                    if (GUILayout.Button("Previous")) page--;
                GUILayout.Label($"{page + 1} / {pages}", EditorStyles.centeredGreyMiniLabel);
                using (new EditorGUI.DisabledScope(page >= pages - 1))
                    if (GUILayout.Button("Next")) page++;
            }
        }

        private void ModelView(string path, GameObject root, Object[] assets)
        {
            var meshes = assets.OfType<Mesh>().OrderBy(m => m.name).ToArray();
            var renderers = root.GetComponentsInChildren<Renderer>(true);
            ReadOnlyObject("Model", root, typeof(GameObject));
            if (report != null) EditorGUILayout.LabelField("Format", report.layout ?? "");
            EditorGUILayout.LabelField("Meshes", meshes.Length.ToString());
            EditorGUILayout.LabelField("Triangles", (report?.triangles ?? 0).ToString());
            EditorGUILayout.LabelField("Rigid / Skinned", $"{renderers.OfType<MeshRenderer>().Count()} / {renderers.OfType<SkinnedMeshRenderer>().Count()}");
            EditorGUILayout.LabelField("Enabled renderers", renderers.Count(r => r.enabled).ToString());
            if (GUILayout.Button("Preview Model and Animations")) ZoidsPreview.Open(path);
            meshesExpanded = EditorGUILayout.Foldout(meshesExpanded, "Mesh assets", true);
            if (meshesExpanded)
            {
                PageControls(ref meshPage, meshes.Length);
                foreach (var mesh in meshes.Skip(meshPage * PageSize).Take(PageSize))
                {
                    AssetRow(mesh, typeof(Mesh));
                    EditorGUILayout.LabelField($"{mesh.vertexCount} vertices  •  {mesh.subMeshCount} submeshes", EditorStyles.miniLabel);
                }
            }
            if (report?.warnings != null && report.warnings.Length > 0)
                EditorGUILayout.HelpBox($"{report.warnings.Length} import warnings. Expand Import report for details.", MessageType.Warning);
        }

        private void RigView(GameObject root)
        {
            var skins = root.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            var bones = root.GetComponentsInChildren<Transform>(true)
                .Where(t => t != root.transform && t.parent != root.transform &&
                    !t.GetComponent<MeshFilter>() && !t.GetComponent<SkinnedMeshRenderer>()).ToArray();
            EditorGUILayout.LabelField("Imported joints", (report?.joints ?? bones.Length).ToString());
            EditorGUILayout.LabelField("Skinned renderers", skins.Length.ToString());
            if (report != null)
            {
                EditorGUILayout.LabelField("IK chains / joints covered", $"{report.ikChains} / {report.ikCoveredJoints}");
                EditorGUILayout.LabelField("Rest pose changes", report.restPoseChangedJoints.ToString());
                EditorGUILayout.LabelField("Applied envelope space", report.envelopeSpace ?? "Not reported");
                EditorGUILayout.LabelField("Owner / Root / Fallback", $"{report.envelopeOwnerSpaceParts} / {report.envelopeRootParts} / {report.envelopeFallbackParts}");
            }
            bonesExpanded = EditorGUILayout.Foldout(bonesExpanded, "Joint hierarchy", true);
            if (!bonesExpanded) return;
            string filter = EditorGUILayout.TextField("Find joint", boneFilter);
            if (filter != boneFilter) { boneFilter = filter; bonePage = 0; }
            var matches = bones.Where(t => t.name.IndexOf(boneFilter, System.StringComparison.OrdinalIgnoreCase) >= 0).ToArray();
            EditorGUILayout.LabelField("Matches", matches.Length.ToString());
            PageControls(ref bonePage, matches.Length);
            foreach (var joint in matches.Skip(bonePage * PageSize).Take(PageSize))
            {
                EditorGUILayout.LabelField(AnimationUtility.CalculateTransformPath(joint, root.transform), EditorStyles.wordWrappedMiniLabel);
                EditorGUILayout.LabelField($"P {joint.localPosition:F3}  R {joint.localEulerAngles:F2}  S {joint.localScale:F3}", EditorStyles.wordWrappedMiniLabel);
            }
        }

        private void AnimationView(string path, Object[] assets)
        {
            var clips = assets.OfType<AnimationClip>().OrderBy(c => c.name).ToArray();
            EditorGUILayout.LabelField("Animation clips", clips.Length.ToString());
            if (report != null)
            {
                EditorGUILayout.LabelField("Embedded / Bank", $"{report.embeddedAnimations} / {report.bankAnimations}");
                EditorGUILayout.LabelField("Bank", report.paired ? "Paired" : report.bankAvailable ? "Available (not paired)" : "Not found");
                if (!string.IsNullOrEmpty(report.bankPath))
                    EditorGUILayout.LabelField(report.bankPath, EditorStyles.wordWrappedMiniLabel);
            }
            if (GUILayout.Button("Preview Model and Animations")) ZoidsPreview.Open(path);
            using (new EditorGUI.DisabledScope(clips.Length == 0))
                if (GUILayout.Button("Export Animation Clips")) { ImportMenu.ExportClips(path); GUIUtility.ExitGUI(); }
            string filter = EditorGUILayout.TextField("Find clip", clipFilter);
            if (filter != clipFilter) { clipFilter = filter; clipPage = 0; }
            var matches = clips.Where(c => c.name.IndexOf(clipFilter, System.StringComparison.OrdinalIgnoreCase) >= 0).ToArray();
            EditorGUILayout.LabelField("Matches", matches.Length.ToString());
            PageControls(ref clipPage, matches.Length);
            foreach (var clip in matches.Skip(clipPage * PageSize).Take(PageSize))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    using (new EditorGUI.DisabledScope(true)) EditorGUILayout.ObjectField(clip, typeof(AnimationClip), false);
                    if (GUILayout.Button("Play", GUILayout.Width(45))) ZoidsPreview.Open(path, clip);
                    if (GUILayout.Button("Select", GUILayout.Width(50))) { Selection.activeObject = clip; GUIUtility.ExitGUI(); }
                }
                EditorGUILayout.LabelField($"{clip.length:F3}s  •  {clip.frameRate:F0} fps", EditorStyles.miniLabel);
            }
        }

        private SerializedProperty FindRemap(string source)
        {
            var list = serializedObject.FindProperty("materialRemaps");
            for (int i = 0; i < list.arraySize; i++)
            {
                var entry = list.GetArrayElementAtIndex(i);
                if (entry.FindPropertyRelative("source").stringValue == source) return entry;
            }
            return null;
        }

        private void SetRemap(string source, Material replacement)
        {
            var entry = FindRemap(source);
            if (entry == null)
            {
                if (!replacement) return;
                var list = serializedObject.FindProperty("materialRemaps");
                int index = list.arraySize;
                list.InsertArrayElementAtIndex(index);
                entry = list.GetArrayElementAtIndex(index);
                entry.FindPropertyRelative("source").stringValue = source;
            }
            entry.FindPropertyRelative("material").objectReferenceValue = replacement;
        }

        private void TextureSettings(string path)
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Texture Selection", EditorStyles.boldLabel);
            using (new EditorGUI.DisabledScope(!Enabled("importGeometry") || !Enabled("importTextures")))
            {
                Field("textureSource");
                var source = (ZoidsTextureSource)serializedObject.FindProperty("textureSource").enumValueIndex;
                if (source == ZoidsTextureSource.Embedded) return;
                if (source == ZoidsTextureSource.TplVariant)
                {
                    var variant = serializedObject.FindProperty("textureVariant");
                    string[] found = TextureVariants.Find(path).Keys.ToArray();
                    if (found.Length == 0)
                        EditorGUILayout.HelpBox("No matching variants in the nearest all_tex folder.", MessageType.Warning);
                    // Preserve missing choices instead of silently switching the selected skin.
                    string currentChoice = string.IsNullOrEmpty(variant.stringValue) ? "A" : variant.stringValue;
                    string[] choices = found.Contains(currentChoice) ? found : new[] { currentChoice }.Concat(found).ToArray();
                    string[] labels = choices.Select(v => found.Contains(v) ? "Variant " + v : v + " (missing)").ToArray();
                    int index = System.Array.IndexOf(choices, currentChoice);
                    int next = EditorGUILayout.Popup("Texture Variant", index, labels);
                    if (next >= 0 && next < choices.Length) variant.stringValue = choices[next];
                }
                else Field("customTexture");

                var target = serializedObject.FindProperty("textureTarget");
                string selected = target.stringValue ?? "";
                string[] names = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Material>()
                    .Select(m => m.name).Distinct().OrderBy(n => n).ToArray();
                if (selected.Length > 0 && !names.Contains(selected))
                    names = new[] { selected }.Concat(names).ToArray();
                string[] values = new[] { "" }.Concat(names).ToArray();
                string[] display = new[] { "Auto (unique largest compatible texture)" }.Concat(names).ToArray();
                int picked = EditorGUILayout.Popup("Target Material", System.Array.IndexOf(values, selected), display);
                if (picked >= 0 && picked < values.Length) target.stringValue = values[picked];
                EditorGUILayout.HelpBox("The selection replaces the shared atlas of the target material. Other textures, UVs and rig are unchanged. External material remaps override generated materials. Click Apply to update the preview.", MessageType.Info);
            }
        }

        private void MaterialRemaps(string path)
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("External Materials", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("Extract creates one editable .mat per source material and independent copies of embedded textures. Existing assets and active remaps are reused, never overwritten. Apply to bind the materials to the model.", MessageType.Info);
            var materials = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Material>().OrderBy(m => m.name).ToArray();
            using (new EditorGUI.DisabledScope(materials.Length == 0))
            {
                if (GUILayout.Button("Extract Materials"))
                {
                    int created = 0, reused = 0, failed = 0;
                    foreach (var material in materials)
                    {
                        var entry = FindRemap(material.name);
                        if (entry != null && entry.FindPropertyRelative("material").objectReferenceValue)
                        { reused++; continue; }
                        try
                        {
                            Material extracted = ImportMenu.ExtractMaterial(path, material, out bool isNew);
                            SetRemap(material.name, extracted);
                            if (isNew) created++; else reused++;
                        }
                        catch (System.Exception ex)
                        {
                            failed++;
                            Debug.LogError("Material extraction failed for " + material.name + ": " + ex.Message);
                        }
                    }
                    AssetDatabase.SaveAssets();
                    Debug.Log($"Zoids material extraction: {created} created, {reused} reused, {failed} failed. Apply to update the model.");
                }
            }
            if (GUILayout.Button("Clear Material Remaps"))
                serializedObject.FindProperty("materialRemaps").ClearArray();
            PageControls(ref remapPage, materials.Length);
            foreach (var generated in materials.Skip(remapPage * PageSize).Take(PageSize))
            {
                var entry = FindRemap(generated.name);
                Material currentMaterial = entry == null ? null : entry.FindPropertyRelative("material").objectReferenceValue as Material;
                EditorGUI.BeginChangeCheck();
                var next = EditorGUILayout.ObjectField(generated.name, currentMaterial, typeof(Material), false) as Material;
                if (EditorGUI.EndChangeCheck())
                {
                    if (!next || ImportMenu.ValidExternalMaterial(path, next))
                        SetRemap(generated.name, next);
                    else Debug.LogWarning("Choose a standalone .mat that does not reference sub-assets of this DAT. Extract Materials creates independent textures.");
                }
            }
        }

        private void MaterialView(Object[] assets)
        {
            var materials = assets.OfType<Material>().OrderBy(m => m.name).ToArray();
            var textures = assets.OfType<Texture2D>().ToArray();
            EditorGUILayout.LabelField("Materials", materials.Length.ToString());
            EditorGUILayout.LabelField("Textures", textures.Length.ToString());
            EditorGUILayout.LabelField("Applied external remaps", (report?.remappedMaterials ?? 0).ToString());
            if (report != null)
            {
                if (!string.IsNullOrEmpty(report.textureStatus)) EditorGUILayout.HelpBox(report.textureStatus, report.textureStatus.StartsWith("Embedded fallback") ? MessageType.Warning : MessageType.Info);
                if (!string.IsNullOrEmpty(report.texturePath)) EditorGUILayout.LabelField("Texture source", report.texturePath, EditorStyles.wordWrappedLabel);
                if (!string.IsNullOrEmpty(report.textureTarget)) EditorGUILayout.LabelField("Texture target", report.textureTarget);
                EditorGUILayout.LabelField("Visible renderers", report.visibleRenderers.ToString());
                EditorGUILayout.LabelField("Merged material sources", report.mergedMaterialSources.ToString());
                EditorGUILayout.LabelField("Hidden material slots skipped", report.hiddenMaterialSlotsSkipped.ToString());
            }
            EditorGUILayout.HelpBox("Generated fallback materials remain available. Shader Override and Import Textures do not overwrite external material edits.", MessageType.Info);
            PageControls(ref materialPage, materials.Length);
            foreach (var material in materials.Skip(materialPage * PageSize).Take(PageSize))
            {
                AssetRow(material, typeof(Material));
                EditorGUILayout.LabelField(material.shader ? material.shader.name : "No shader", EditorStyles.miniLabel);
                if (!material.shader) continue;
                foreach (string propertyName in material.GetTexturePropertyNames())
                {
                    Texture texture = material.GetTexture(propertyName);
                    if (texture) ReadOnlyObject(propertyName, texture, typeof(Texture));
                }
            }
        }

        private void PrmView()
        {
            EditorGUILayout.LabelField("Control Parameters", EditorStyles.boldLabel);
            if (!string.IsNullOrEmpty(prm.catalogPath))
            {
                EditorGUILayout.LabelField("Zoids ID", prm.idpId.ToString("D3"));
                EditorGUILayout.LabelField("Zoids name", prm.catalogUnusedSlot ? "Unused ID / Reserved" : string.IsNullOrEmpty(prm.catalogName) ? "Unresolved" : prm.catalogName);
                EditorGUILayout.LabelField("Primary name (0x00)", string.IsNullOrEmpty(prm.catalogPrimaryName) ? "—" : prm.catalogPrimaryName);
                EditorGUILayout.LabelField("Alternate name (0x1F)", string.IsNullOrEmpty(prm.catalogAlternateName) ? "—" : prm.catalogAlternateName);
                if (!string.IsNullOrEmpty(prm.catalogEncoding))
                    EditorGUILayout.LabelField(prm.catalogEncoding, EditorStyles.wordWrappedMiniLabel);
                EditorGUILayout.LabelField("Model code", prm.catalogUnusedSlot ? "Not assigned" : string.IsNullOrEmpty(prm.catalogModel) ? "Unresolved" : prm.catalogModel);
                EditorGUILayout.LabelField("Catalog", prm.catalogPath, EditorStyles.wordWrappedLabel);
                EditorGUILayout.HelpBox(prm.catalogStatus ?? "Catalog unavailable", MessageType.Info);
                if (!string.IsNullOrEmpty(prm.catalogModelPath))
                {
                    var model = AssetDatabase.LoadMainAssetAtPath(prm.catalogModelPath);
                    if (model) ReadOnlyObject("Model asset", model, typeof(Object));
                }
            }
            EditorGUILayout.LabelField("Layout", prm.layout);
            EditorGUILayout.LabelField("Size", $"{prm.byteLength} bytes (0x{prm.byteLength:X})");
            EditorGUILayout.LabelField("VS III extended fields", prm.hasVs3Extension ? "Present by size" : "Not present");
            EditorGUILayout.HelpBox(prm.orderEvidence, prm.decoded || prm.catalogUnusedSlot ? MessageType.Info : MessageType.Warning);
            if (GUILayout.Button("Audit PRM"))
            {
                var audit = new System.Text.StringBuilder($"Zoids PRM audit: {((ZoidsImporter)target).assetPath}\n{prm.layout}; {prm.byteLength} bytes; {prm.orderEvidence}\n");
                if (!string.IsNullOrEmpty(prm.catalogPath))
                {
                    audit.AppendLine($"IDP ID {prm.idpId:D3}; name={prm.catalogName}; model={prm.catalogModel}; table={prm.catalogPath}; {prm.catalogStatus}");
                    audit.AppendLine($"Primary name={prm.catalogPrimaryName}; alternate name={prm.catalogAlternateName}; {prm.catalogEncoding}");
                    audit.AppendLine($"Primary hex={prm.catalogPrimaryHex}; alternate hex={prm.catalogAlternateHex}");
                }
                foreach (var word in prm.words ?? System.Array.Empty<PrmWord>())
                    if (word.group != "Raw / unknown")
                        audit.AppendLine($"0x{word.offset:X3} {word.name}: {(string.IsNullOrEmpty(word.floatText) ? word.integer.ToString() : word.floatText)} ({word.hex})");
                Debug.Log(audit.ToString(), target);
            }
            if (!prm.decoded) return;
            int next = EditorGUILayout.Popup("Parameter group", prmGroup, PrmGroups);
            if (next != prmGroup) { prmGroup = next; prmPage = 0; }
            var words = (prm.words ?? System.Array.Empty<PrmWord>()).Where(w => w.group == PrmGroups[prmGroup]).ToArray();
            PageControls(ref prmPage, words.Length);
            foreach (var word in words.Skip(prmPage * PageSize).Take(PageSize))
            {
                EditorGUILayout.LabelField($"0x{word.offset:X3}  {word.name}", EditorStyles.wordWrappedLabel);
                EditorGUILayout.LabelField(string.IsNullOrEmpty(word.floatText) ? word.integer.ToString() : word.floatText, word.hex, EditorStyles.miniLabel);
            }
            EditorGUILayout.HelpBox("Values are raw source units, read-only. Unknown fields and unswapped tail bytes are preserved in Copy JSON.", MessageType.None);
        }

        private void Voice()
        {
            int count = voice.scriptOffsets?.Length ?? 0;
            EditorGUILayout.LabelField(voice.layout + "  •  " + count + " script slots", EditorStyles.boldLabel);
            if (count == 0)
            {
                EditorGUILayout.HelpBox("No script slots in this asset.", MessageType.Info);
                return;
            }

            int last = count - 1;
            script = Mathf.Clamp(script, 0, last);
            if (last > 0)
                script = Mathf.Clamp(EditorGUILayout.IntSlider("Script ID", script, 0, last), 0, last);
            else
                EditorGUILayout.LabelField("Script ID", "0");

            int offset = voice.scriptOffsets[script];
            if (offset == 0) { EditorGUILayout.LabelField("Empty script slot"); return; }
            long relative = offset - 4L - 4L * count;
            if (relative < 0 || relative % 8 != 0 || voice.rules == null || relative / 8 >= voice.rules.Length)
            {
                EditorGUILayout.HelpBox($"Invalid rule offset for script {script}: {offset}", MessageType.Warning);
                return;
            }
            int start = (int)(relative / 8);
            for (int i = start; i < voice.rules.Length && i < start + 20; i++)
            {
                var rule = voice.rules[i];
                if (rule.kind == 0) break;
                if (rule.choices == null || rule.choices.Length == 0)
                {
                    EditorGUILayout.HelpBox($"No choices for rule at 0x{rule.offset:X}", MessageType.Warning);
                    continue;
                }
                string choice = (rule.flags & 1) == 0 ? rule.choices[0].ToString()
                    : "random [" + string.Join(", ", rule.choices) + "]";
                EditorGUILayout.LabelField($"0x{rule.offset:X}   {rule.condition} ({rule.kind}) = {rule.value}   →   {choice}",
                    EditorStyles.wordWrappedLabel);
            }
        }

        private void MissionView()
        {
            EditorGUILayout.LabelField($"{mission.layout}  •  Stage {mission.stage}", EditorStyles.boldLabel);
            EditorGUILayout.LabelField($"End kind {mission.endKind}   Condition {mission.endCondition}   Target {mission.target}");
            EditorGUILayout.LabelField($"Health {mission.health}   Kills {mission.kills}   Time {mission.time}");
            details = EditorGUILayout.Foldout(details, "Unit positions and waves", true);
            if (!details) return;
            foreach (var unit in mission.units)
                if (unit.kind != 0)
                    EditorGUILayout.LabelField($"#{unit.slot}   Kind {unit.kind}   Model {unit.species}   X {unit.x}   Z {unit.z}   Enabled {unit.enabled}",
                        EditorStyles.wordWrappedLabel);
            foreach (var wave in mission.waves)
                if (wave.active)
                    EditorGUILayout.LabelField($"Wave {wave.slot}   Model {wave.species} × {wave.count}   Frames {wave.frames}",
                        EditorStyles.wordWrappedLabel);
        }
    }
}
