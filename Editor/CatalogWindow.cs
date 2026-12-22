using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace MusafirEx.ZoidsVSIII2Unity
{
    internal sealed class CatalogWindow : EditorWindow
    {
        private static readonly string[] Tabs = { "Zoids", "Parts / Weapons", "Projectiles", "Pilots", "Effects" };
        private const int PageSize = 30;
        private string folder = "", status = "", query = "";
        private SourceOrder sourceOrder = SourceOrder.Auto;
        private CatalogDatabase database;
        private int tab, selectedId = -1, page;
        private bool showEmpty, rawDetails, compatibilityDetails;
        private Vector2 listScroll, detailScroll;

        [MenuItem("Tools/ZoidsVSIII2Unity/Catalog Database")]
        private static void Open()
        {
            var window = GetWindow<CatalogWindow>("Catalog Database");
            window.minSize = new Vector2(720, 440);
            if (string.IsNullOrEmpty(window.folder)) window.UseSelection();
            window.Show();
        }

        private static string Child(string directory, string name, bool isDirectory)
        {
            if (!Directory.Exists(directory)) return null;
            return (isDirectory ? Directory.EnumerateDirectories(directory) : Directory.EnumerateFiles(directory))
                .FirstOrDefault(path => string.Equals(Path.GetFileName(path), name, StringComparison.OrdinalIgnoreCase));
        }

        private static string LocateCatalogFolder(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            if (!Directory.Exists(path)) path = Path.GetDirectoryName(path);
            for (string parent = path; !string.IsNullOrEmpty(parent); parent = Path.GetDirectoryName(parent))
            {
                if (Child(parent, "n_Zoid.dat", false) != null) return parent;
                string etc = Child(parent, "etc", true);
                if (etc != null && Child(etc, "n_Zoid.dat", false) != null) return etc;
                if (string.Equals(parent, "Assets", StringComparison.OrdinalIgnoreCase)) break;
            }
            return null;
        }

        private void UseSelection()
        {
            try
            {
                string path = AssetDatabase.GetAssetPath(Selection.activeObject);
                string located = LocateCatalogFolder(path);
                if (located == null) { status = "Select the etc folder or a file under the local data root."; return; }
                SetFolder(located);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException)
            { status = ex.Message; }
        }

        private void SetFolder(string path)
        {
            folder = path.Replace('\\', '/');
            database = null;
            status = "Click Read Database to inspect the local catalogs.";
        }

        private static SourceOrder InferOrder(string directory)
        {
            string parent = Path.GetDirectoryName(directory.TrimEnd('/', '\\'));
            if (string.IsNullOrEmpty(parent)) return SourceOrder.Auto;
            string zoid = Child(parent, "zoid", true);
            if (zoid == null) return SourceOrder.Auto;
            var orders = new HashSet<SourceOrder>();
            foreach (string sub in new[] { zoid, Child(zoid, "low", true), Child(zoid, "HG", true) })
            {
                if (sub == null) continue;
                foreach (string file in Directory.EnumerateFiles(sub).Where(f =>
                    Path.GetExtension(f).Equals(".dat", StringComparison.OrdinalIgnoreCase)).Take(128))
                {
                    SourceOrder value = PrmParameters.ModelOrder(file);
                    if (value != SourceOrder.Auto) orders.Add(value);
                    if (orders.Count > 1) return SourceOrder.Auto;
                }
            }
            return orders.Count == 1 ? orders.First() : SourceOrder.Auto;
        }

        private byte[] ReadTable(string file, int size, bool optional)
        {
            string path = Child(folder, file, false);
            if (path == null)
            {
                if (optional) return null;
                throw new InvalidDataException("Missing " + file);
            }
            long length = new FileInfo(path).Length;
            BinaryData.Require(length > 0 && length % size == 0 && length / size <= 8192,
                $"{file}: invalid table size {length} for records of 0x{size:X} bytes.");
            return BinaryData.Load(path);
        }

        private void Read()
        {
            database = null;
            status = "";
            try
            {
                if (!Directory.Exists(folder)) throw new InvalidDataException("Choose the local etc folder.");
                SourceOrder order = sourceOrder == SourceOrder.Auto ? InferOrder(folder) : sourceOrder;
                if (order == SourceOrder.Auto)
                    throw new InvalidDataException("No consistent model byte order detected. Choose GameCube (big endian) or ZoidsPC (little endian).");
                database = CatalogReader.Read(ReadTable("n_Zoid.dat", CatalogReader.UnitSize, false),
                    ReadTable("n_Parts.dat", CatalogReader.PartSize, false),
                    ReadTable("n_Bullet.dat", CatalogReader.ProjectileSize, false),
                    ReadTable("n_Person.dat", CatalogReader.PilotSize, true),
                    ReadTable("n_Effect.dat", CatalogReader.EffectSize, true), order);
                var v = database.validation;
                status = $"Read {database.sourceOrder}: {v.unitRows} unit slots ({v.namedModelUnits} named/model-coded, " +
                    $"{v.reservedUnits} reserved, {v.placeholderUnits} placeholder, {v.namedNoModelUnits} no model), " +
                    $"{v.partRows} parts, {v.projectileRows} projectiles, {v.pilotRows} pilots, {v.effectRows} effects. " +
                    $"Unresolved part references: {v.unresolvedDefaultPartReferences}; projectile references: {v.unresolvedProjectileReferences}; " +
                    $"missing mount-group mappings: {v.missingMountGroupMappings}. Default selection is not runtime equipment.";
                selectedId = -1; page = 0; listScroll = detailScroll = Vector2.zero;
                Debug.Log("[Zoids Catalog] " + status);
            }
            catch (Exception ex) when (ex is IOException || ex is InvalidDataException ||
                ex is UnauthorizedAccessException || ex is ArgumentException)
            {
                status = "Database not loaded: " + ex.Message;
                Debug.LogWarning("[Zoids Catalog] " + status);
            }
        }

        private void Export()
        {
            if (database == null) return;
            string path = EditorUtility.SaveFilePanelInProject("Export local catalog", "ZoidsCatalog", "json",
                "Choose a destination for the read-only database snapshot.");
            if (string.IsNullOrEmpty(path)) return;
            if (File.Exists(path) && !EditorUtility.DisplayDialog("Replace JSON?", path, "Replace", "Cancel")) return;
            try
            {
                File.WriteAllText(path, JsonUtility.ToJson(database, true), new System.Text.UTF8Encoding(false));
                AssetDatabase.ImportAsset(path);
                status = "Exported database: " + path;
                Debug.Log("[Zoids Catalog] " + status);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            { status = "Export failed: " + ex.Message; }
        }

        private void OnGUI()
        {
            EditorGUILayout.LabelField("Local Catalog Database", EditorStyles.boldLabel);
            EditorGUILayout.BeginHorizontal();
            string next = EditorGUILayout.TextField("Data folder", folder);
            if (next != folder) SetFolder(next);
            if (GUILayout.Button("Use Selection", GUILayout.Width(110))) UseSelection();
            EditorGUILayout.EndHorizontal();
            var order = (SourceOrder)EditorGUILayout.EnumPopup("Source Order", sourceOrder);
            if (order != sourceOrder) { sourceOrder = order; database = null; status = "Click Read Database."; }
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Read Database")) Read();
            using (new EditorGUI.DisabledScope(database == null))
                if (GUILayout.Button("Export JSON")) Export();
            EditorGUILayout.EndHorizontal();
            if (!string.IsNullOrEmpty(status)) EditorGUILayout.HelpBox(status, database == null ? MessageType.Info : MessageType.None);
            if (database == null) return;
            int nextTab = GUILayout.Toolbar(tab, Tabs);
            if (nextTab != tab) { tab = nextTab; selectedId = -1; page = 0; query = ""; listScroll = detailScroll = Vector2.zero; }
            EditorGUILayout.BeginHorizontal();
            string search = EditorGUILayout.TextField("Search ID / Name / Model", query);
            bool includeEmpty = GUILayout.Toggle(showEmpty, "Show all records");
            EditorGUILayout.EndHorizontal();
            if (search != query || includeEmpty != showEmpty)
            { query = search; showEmpty = includeEmpty; page = 0; selectedId = -1; }
            var records = Entries().Where(r => Matches(r.id, r.label)).ToArray();
            int pages = Math.Max(1, (records.Length + PageSize - 1) / PageSize);
            page = Mathf.Clamp(page, 0, pages - 1);
            EditorGUILayout.BeginHorizontal();
            using (new EditorGUI.DisabledScope(page == 0)) if (GUILayout.Button("Previous", GUILayout.Width(80))) page--;
            GUILayout.Label($"{records.Length} records  |  Page {page + 1}/{pages}");
            using (new EditorGUI.DisabledScope(page + 1 >= pages)) if (GUILayout.Button("Next", GUILayout.Width(80))) page++;
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.BeginHorizontal();
            listScroll = EditorGUILayout.BeginScrollView(listScroll, GUILayout.Width(300));
            foreach (var entry in records.Skip(page * PageSize).Take(PageSize))
                if (GUILayout.Button($"#{entry.id:D3}  {entry.label}", selectedId == entry.id ? EditorStyles.toolbarButton : EditorStyles.miniButton))
                { selectedId = entry.id; detailScroll = Vector2.zero; }
            EditorGUILayout.EndScrollView();
            detailScroll = EditorGUILayout.BeginScrollView(detailScroll);
            if (selectedId >= 0) Details();
            else EditorGUILayout.LabelField("Select a record to inspect its fields.");
            EditorGUILayout.EndScrollView();
            EditorGUILayout.EndHorizontal();
        }

        private static string Display(string primary, string alternate, string code) =>
            (string.IsNullOrEmpty(primary) ? "(no primary name)" : primary) +
            (string.IsNullOrEmpty(alternate) ? "" : " / " + alternate) +
            (string.IsNullOrEmpty(code) ? "" : " [" + code + "]");

        private bool Matches(int id, string name) => string.IsNullOrWhiteSpace(query) ||
            id.ToString().IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
            id.ToString("D3").IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
            name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;

        private IEnumerable<(int id, string label)> Entries()
        {
            switch (tab)
            {
                case 0:
                    foreach (var z in database.zoids)
                        if (showEmpty || z.recordStatus == "namedModel") yield return (z.id, Display(z.primaryName, z.alternateName, z.modelCode) +
                            (z.recordStatus == "namedModel" ? "" : " (" + z.recordStatus + ")"));
                    break;
                case 1:
                    foreach (var p in database.parts)
                        if (showEmpty || !p.empty) yield return (p.id, Display(p.primaryName, p.alternateName, p.modelCode));
                    break;
                case 2:
                    foreach (var p in database.projectiles) yield return (p.id, p.modelCode);
                    break;
                case 3:
                    foreach (var p in database.pilots) yield return (p.id, p.primaryName);
                    break;
                case 4:
                    foreach (var e in database.effects) yield return (e.id, e.code);
                    break;
            }
        }

        private void Jump(int newTab, int id)
        {
            tab = newTab; selectedId = id; page = 0; query = "";
            listScroll = detailScroll = Vector2.zero;
        }

        private void PartLink(string label, int id)
        {
            var part = database.FindPart(id);
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField(label, part == null ? $"ID {id} (unassigned / unresolved)" :
                $"#{id:D3} {Display(part.primaryName, part.alternateName, part.modelCode)}");
            if (part != null && GUILayout.Button("Open", GUILayout.Width(50))) Jump(1, id);
            EditorGUILayout.EndHorizontal();
        }

        private void ProjectileLink(int id)
        {
            var projectile = database.FindProjectile(id);
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("Projectile ID", projectile == null ? id + " (unresolved)" :
                $"{id}: {projectile.modelCode} | Damage {projectile.damage}");
            if (projectile != null && GUILayout.Button("Open", GUILayout.Width(50))) Jump(2, id);
            EditorGUILayout.EndHorizontal();
        }

        private void Details()
        {
            object record;
            switch (tab)
            {
                case 0:
                    if (selectedId >= database.zoids.Length) return;
                    var unit = database.zoids[selectedId]; record = unit;
                    EditorGUILayout.LabelField(Display(unit.primaryName, unit.alternateName, unit.modelCode), EditorStyles.boldLabel);
                    EditorGUILayout.LabelField("Record status", unit.recordStatus);
                    EditorGUILayout.LabelField("Health / Armor / Speed", $"{unit.health} / {unit.armor} / {unit.speed}");
                    EditorGUILayout.LabelField("Default color ID", unit.defaultColor.ToString());
                    EditorGUILayout.LabelField("Default parts (source index / mount slot)", EditorStyles.boldLabel);
                    foreach (var mount in unit.defaultParts)
                        if (showEmpty || mount.hasValidMount)
                            PartLink($"{mount.index} / slot {mount.mountSlot}" +
                                (mount.index < 8 ? " (standard)" : mount.selectedByDefaultRule ? " (option selected)" : " (option inactive)"), mount.partId);
                    EditorGUILayout.LabelField("Special attack mount", unit.superAttackSlot.ToString());
                    PartLink("Special attack part", unit.superAttackPartId);
                    EditorGUILayout.LabelField("Mount group parts", EditorStyles.boldLabel);
                    for (int i = 0; i < unit.mountParts.Length; i++)
                        if (showEmpty || unit.mountParts[i] > 0) PartLink($"Group {i} / point {unit.weaponPoints[i]}", unit.mountParts[i]);
                    compatibilityDetails = EditorGUILayout.Foldout(compatibilityDetails, "Explicit part compatibility references", true);
                    if (compatibilityDetails)
                    {
                        EditorGUILayout.HelpBox("This is a reverse lookup of explicit catalog IDs, not a complete equip rule. Global/sentinel values and runtime restrictions are not inferred.", MessageType.Info);
                        foreach (var part in database.parts.Where(p => p.id > 0 && !p.empty && p.compatibleZoidIds.Contains(unit.id)))
                            PartLink("Listed part", part.id);
                    }
                    break;
                case 1:
                    if (selectedId >= database.parts.Length) return;
                    var item = database.parts[selectedId]; record = item;
                    EditorGUILayout.LabelField(Display(item.primaryName, item.alternateName, item.modelCode), EditorStyles.boldLabel);
                    EditorGUILayout.LabelField("Power / Range / Ammo", $"{item.power} / {item.range} / {item.ammo}");
                    EditorGUILayout.LabelField("Rate (raw) / Category", $"{item.rate} / {item.category}");
                    foreach (int projectile in item.bulletIds) ProjectileLink(projectile);
                    EditorGUILayout.LabelField("Compatibility IDs (raw)", string.Join(", ", item.compatibleZoidIds));
                    EditorGUILayout.HelpBox("Stats are raw game units. Negative and zero IDs are retained without inventing meanings.", MessageType.None);
                    break;
                case 2:
                    if (selectedId >= database.projectiles.Length) return;
                    record = database.projectiles[selectedId]; break;
                case 3:
                    if (selectedId >= database.pilots.Length) return;
                    record = database.pilots[selectedId]; break;
                case 4:
                    if (selectedId >= database.effects.Length) return;
                    record = database.effects[selectedId]; break;
                default: return;
            }
            bool always = tab >= 2;
            rawDetails = EditorGUILayout.Foldout(rawDetails || always, "Decoded record (JSON)", true);
            if (rawDetails || always) EditorGUILayout.TextArea(JsonUtility.ToJson(record, true));
        }
    }
}
