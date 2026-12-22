# ZoidsVSIII2Unity

[![Reader tests](https://github.com/MusafirEx/ZoidsVSIII2Unity/actions/workflows/verify.yml/badge.svg)](https://github.com/MusafirEx/ZoidsVSIII2Unity/actions/workflows/verify.yml)
[![Unity API build](https://github.com/MusafirEx/ZoidsVSIII2Unity/actions/workflows/unity-api.yml/badge.svg)](https://github.com/MusafirEx/ZoidsVSIII2Unity/actions/workflows/unity-api.yml)

**0.1.0-preview.26** is an Editor-only UPM package for Unity 2022.3. It reads local Zoids VS III files into ordinary Unity assets. The package includes a synthetic sample. Compatibility with retail files and visual fidelity still need verification.

## Install via Unity Package Manager (UPM)

**Main branch UPM URL:** [ZoidsVSIII2Unity.git#main](https://github.com/MusafirEx/ZoidsVSIII2Unity.git#main)

In **Window > Package Manager**, choose **+ > Add package from git URL** and paste

```text
https://github.com/MusafirEx/ZoidsVSIII2Unity.git#main
```

The package manifest is at the repository root. The importer is written in C# and runs inside the Editor. No external converter or running copy of ZoidsPC is required.

## Try it without game data

1. Open the **Samples** section of ZoidsVSIII2Unity in Package Manager and import **Reader Check**.
2. Select **Triangle.zvsdat**. The expected report has two joints, two meshes, three triangles, one texture and two clips. The example pairs a GameCube model with a ZoidsPC animation bank to exercise both readers.
3. Click **Preview Model and Animations**. Choose a motion and scrub to 0.05 seconds. At the default settings the child moves from X = −2 to X = −5 at that point, then reaches X = −8 at 0.1 seconds.
4. Select **Pilot.zvssc** and inspect script 0. Select **Mission.zvsmg** to see stage 42, two unit positions and a wave of two units.

## Import your files

Use **Tools > ZoidsVSIII2Unity > Import File...** or select a source file in the Project window and use **Assets > ZoidsVSIII2Unity > Import Selected**. Work from files you have already extracted locally. Keep private game data out of source control.

| Select | Keep nearby | Result |
| --- | --- | --- |
| `zoid/<name>.dat` | `zoid/<name>_b.dat` if present | Model hierarchy, rigid and weighted meshes, materials, textures and joint clips |
| `zoid/low/<name>.dat` or `zoid/HG/<name>.dat` | The bank may also be in the parent folder | The selected model with the corresponding joint animations |
| `chara/v_sc/man_NN.sc` | — | Read-only pilot voice rules with conditions, choice IDs and shared script offsets |
| `menu/map_info_dat/*.mg` | — | Mission stage, objectives, slots, equipment, coordinates and waves |

Valid HSD model DAT files under `Assets` are automatically detected and assigned to ZoidsImporter after Unity imports them. Existing DAT files are checked when the updated package loads. The detector skips animation banks, unsupported formats and DAT files assigned to other importers.

To manually import a model already inside `Assets`, select the original `name.dat` and choose **Assets > ZoidsVSIII2Unity > Import Selected**. The importer is applied to that file in place, preserving its asset path and GUID. You can also select **ZoidsImporter** in the asset's Importer dropdown. Keep `name_b.dat` alongside the model (or in the parent directory for low/HG variants). The bank is paired automatically; it does not need its own importer.

For models outside the project, **Import File...** copies `name.dat` and its bank (if present) into `Assets/ZoidsVSIII/` with their original extensions and applies the importer to the model. Repeated external imports choose an unused matching model/bank name. Generic DAT files keep their own default importers. Existing `.zvsdat` and `.zvsbank` assets continue to work. The script and mission menu still creates `.zvssc` and `.zvsmg` copies.

## Work with the result

- Drag the imported model into a scene. The root has an Animator when clips are available. Assign a controller for runtime playback. Each model has a separate `Model_XX` branch. Public socket names such as `mtp_0_joint` are preserved.
- Select the main model for **Scale**, **Mirror X**, **Flip V**, **Reverse Winding**, texture options, shader override and frame rate. Click **Apply** after changing settings. Scale affects meshes, bind matrices and animated translations together.
- The model DAT Inspector has four tabs: **Model** (scale, geometry and mesh inventory), **Rig** (rest pose, envelope space, IK/expressions and searchable joints), **Animation** (bank controls, searchable clips, playback and export), and **Material** (texture import, shader override and generated material/texture references). Apply/Revert works across the tabs; imported-result panels show the last applied import. By default, **Merge Equivalent Materials** shares generated materials with identical tint and shared texture data, and **Import Hidden Materials** is off (hidden meshes remain, but their material slots are omitted). Distinct explicit external remaps are preserved. Material counts need not equal mesh counts because meshes can share materials. Existing external assets are not deleted. In Material, use **Extract Materials** to create editable `.mat` assets in `<model>_Materials/` and independent copied `Texture2D` assets in its `Textures/` subfolder. The source-material IDs are used for remapping, not mesh order. Existing files and active remaps are never overwritten. Click **Apply** to bind the external materials; change or clear individual slots (or Clear Material Remaps) and Apply to restore generated fallbacks. External materials must be standalone `.mat` files without dependencies on the DAT itself. Generated sub-assets are retained and reimport never rewrites the external assets.
- In **Preview Model and Animations**, drag to orbit, scroll to zoom and use **Frame** to recenter. Switch to **Rest pose** to inspect the skeleton's original placement. Use Previous frame, Next frame or the frame input to examine individual frames. The preview uses a separate preview scene, refreshes skinned mesh snapshots after sampling, and loops playback by default. Select an AnimationClip sub-asset and use Preview Selected Model to open that clip directly.
- **Texture Selection** (Material tab): Embedded keeps the original DAT atlas. TPL Variant discovers matching `<model>_A.tpl`, `<model>_B.tpl`, etc. in the nearest `all_tex` folder (including parents of low/HG folders). Custom Texture accepts an independent Unity Texture2D (PNG, JPG, TGA, imported TPL, etc.). Choose a Target Material or leave Auto to select the unique largest visible UV-mapped texture group compatible with the variant. A variant must have one image with matching GX format and dimensions; ambiguous or missing targets retain the embedded texture and report a warning. Custom images may have different resolutions; matching atlas layout and aspect ratio is recommended. Click Apply and open Preview Model and Animations to inspect the selected skin. Only the target's shared texture group changes; other texture groups, mesh UVs, rig and animation are unchanged. Existing external material remaps take precedence and are never overwritten. Selection is stored per model importer.
- Standalone `.tpl` files import directly as Texture2D assets (one per image, mipmaps generated by Unity). Supports the same GX formats as the DAT reader, including CMPR and indexed textures with palettes. Local TPL and custom files are dependencies; the original source files are not modified.
- **Local Catalog Database:** Select the `etc` directory (or any file under its data root), then open **Tools > ZoidsVSIII2Unity > Catalog Database**. Click **Use Selection**, choose Source Order or use Auto (model-header evidence), then **Read Database**. Core files are `n_Zoid.dat`, `n_Parts.dat`, and `n_Bullet.dat`; optional `n_Person.dat` and `n_Effect.dat` are read when present. The searchable tabs retain original record IDs, including empty/reserved slots, and link unit default part IDs and mount indices to parts and projectile records. Explicit compatibility IDs are inspectable, but full equip eligibility, bone attachment mapping, effect semantics and runtime behavior are not reconstructed. Numeric stats retain raw source units. **Export JSON** writes a local structured dataset after choosing a destination; no source DAT files are changed. Only locally supplied data is read and no game catalog is included in the package.
- **Catalog schema v2:** `primaryName` and `alternateName` preserve the decoded original labels (including Japanese); `englishName` is intentionally blank for a later translation pass. Raw name hex is retained. Every original row/ID and signed sentinel remains, while `recordStatus` distinguishes named/model-coded, named/no model, reserved (including reserved with model), placeholder and empty rows. Model-coded names are not a verified playable roster. `hasValidMount` is distinct from `selectedByDefaultRule` (option slots 8/9 require point flag 1). The latter is only the catalog selection rule, not final runtime equipped state: additional option flags and other runtime overrides are not simulated. `mountGroupIndices` records all part-ID matches, without inventing a bone or forcing a single match. The exported `validation` records counts and bounded issues; link statuses distinguish missing, sentinel, marked, unresolved and resolved references. Re-export to obtain v2; v1 is not silently overwritten.
- Expand a model for its mesh, texture, material, report and clip sub-assets. **Tools > ZoidsVSIII2Unity > Export Selected Clips** creates editable `.anim` copies in a new folder beside the model. Clips bind to the imported root. Renaming bones or introducing a new root changes the binding paths.
- **PRM control parameters:** select a model `.prm` under `zoid/` (with a verified sibling `.dat`) or use **Assets > ZoidsVSIII2Unity > Import Selected** for other PRMs, including IDP. The native extension is retained. For `zoid/IDP/zoid_NNN.prm`, the numeric ID resolves against the local `etc/n_Zoid.dat` catalog. If found, the Inspector reports its English name, model code and model asset; matching model headers can infer byte order and enable auto-assignment. Missing catalog/model evidence is reported without guessing. Both name fields are decoded using CP932/Shift-JIS (full-width alternate labels are normalized); the audit retains original hexadecimal bytes and reports unsupported sequences. The Japanese reserved-ID marker with no model code is shown as an unused slot, not a failed model lookup; its byte order is not guessed. No roster is embedded. The Inspector displays raw movement, animation, ground-mode, action and camera values in groups, plus known VS III extension words. Byte order is inferred from the sibling DAT when possible; select Source Order explicitly for headerless standalone files. Audit PRM logs decoded group values. Copy JSON preserves all bytes, including unknown gaps/tail. Values are read-only and no gameplay behavior is generated.
- Select an imported script or mission to inspect its records or use **Copy JSON**. Both are stored as TextAssets. If a mission has ambiguous byte order, set **Source Order** to **GameCube** or **ZoidsPC** and apply. Script reading covers pilot voice rules. It does not execute a script, extract audio or reconstruct gameplay source.
- **Audit Model and Animation Bindings** in the Inspector (or **Tools > ZoidsVSIII2Unity > Audit Selected Model**) logs the imported mesh, material, texture and clip counts, clip durations, curve counts and missing transform binding paths in the Unity Console. Each clip is sampled at five evenly spaced times on an isolated model clone. The audit counts moving joints and flags non-finite transforms; clips unchanged at the sampled times are reported separately. The audit also compares sampled vertices of enabled renderers to identify clips that move visible geometry. **Copy Import Report** gives the detected layout, counts, bank path, separate embedded/bank clip counts, pairing status and warnings. For a mismatch, record the filename, source layout, Unity version, render pipeline, clip ID, frame, joint and expected behavior.

The IK solver reads active second-joint RObj bend limits (types 5/6) and applies them in rest pose and sampled clips. Ordinary joint rotation limits (types 1–6) are applied before expressions, and local expression inputs use the original Euler channels rather than decomposed quaternions. Other limit types and game-specific runtime pose overrides are not yet reproduced.

For text files, select a `.txt` and choose **Assets > ZoidsVSIII2Unity > Decode Selected TXT**. The read-only window supports Auto (UTF-8/BOM or CP932 fallback), CP932 and UTF-8. Control bytes are escaped for display, and source hex is available for audit. Original files are never rewritten; custom binary control codes are not interpreted.

Native `.p_a` files under `zoid/mdp` import as read-only slider/motion reports. The matching model header supplies byte-order evidence; otherwise select Source Order. Inspect slider joint indices, rotation/scale limits, motion index/flag tables and raw extension bytes. Audit P_A logs the source bytes and decoded tables. No slider is applied to the model automatically.

## Catalog export and bilingual database workflow

The Catalog Database reader exports a **raw local schema v2 JSON**. Keep this export as the source of truth. A filtered Japanese/English catalog is an optional downstream dataset created from your own export, not a bundled roster or an automatic translation feature of preview.26.

1. Select the local `etc` folder, open **Tools > ZoidsVSIII2Unity > Catalog Database**, click **Use Selection**, choose the correct Source Order, then **Read Database**.
2. Click **Export JSON** and keep the unfiltered output (for example, `ZoidsCatalog.json`).
3. For a smaller application database, filter the `zoids` array by `recordStatus`, `placeholder` and `hasModelCode`: exclude placeholders and records with no model code, while keeping `reservedWithModel` entries. Do not renumber any IDs.
4. Revalidate compatibility references against the remaining Zoid IDs. In a fixed-width `compatibleZoidIds` array, replace excluded targets with the existing `-1` sentinel, update the corresponding status, and retain the removed references separately for provenance. Do not interpret an empty compatibility list as proof that equipment fits every Zoid.
5. Populate `englishName` from the decoded Japanese name and available English labels. Keep `primaryName`, `alternateName` and raw name bytes unchanged; use `englishNameStatus` to distinguish provisional translations, candidates and technical labels. A reserved model's shared model code is evidence for a candidate base identity, not proof of a playable variant.
6. Recompute validation counts after filtering. Store the derived dataset separately from the raw export.

### Example from a local catalog audit

These counts describe one locally exported dataset, not a guarantee for every game build.

| Zoid record category | Raw | Filtered |
| --- | ---: | ---: |
| Named with model code | 231 | 231 |
| Named without model code | 2 | 0 |
| Reserved without model code | 20 | 0 |
| Reserved with model code | 4 | 4 |
| Placeholder | 43 | 0 |
| **Total** | **300** | **235** |

The filtered example retains 84 unique Zoid model codes, 451 part rows, 131 projectile rows, 121 pilot rows and 136 effect rows. Filtering applies only to the Zoid table: equipment, pilot and effect records must not be discarded just because they have no model. The local bilingual pass populated names for 235 Zoid records, 450 part records and 119 pilot records; three genuinely blank source names remain blank.

The audit removed 162 compatibility target references and found no unresolved default-part, special-attack, projectile, compatibility or effect references in the filtered result. One missing mount-group mapping and 13 multiple mappings remain; these are investigation items, not fixed runtime attachment behavior. Records with technical names or section labels may still have a model code and are not necessarily playable.

### Using a derived catalog in Unity

- Look up records by their explicit `id`, not their index in the JSON array: filtered IDs are sparse.
- Use `englishName` for display when nonempty, otherwise fall back to `primaryName`. The source-language and alternate labels remain available for search.
- Use `modelCode` to resolve locally imported model assets. More than one catalog record may share the same model; do not merge their stats, default parts or IDs on that basis.
- Treat `englishNameStatus` and root `translationStatus` as provenance. Names can be provisional translations or romanizations, not an official complete English localization.
- The optional derived-file names `ZoidsCatalog_Clean.json` and `ZoidsCatalog_Clean_EN.json` refer to local post-processing outputs. Neither file is shipped in the repository, and the current Editor exporter does not generate them automatically.

## Format coverage

| Area | Supported | Preview limits |
| --- | --- | --- |
| Archives | Big-endian GameCube HSD and little-endian ZoidsPC Z64H v1. Relocated zero can point to a valid object. Roots include `scene_data`, `*_model_set` and `*_joint`. | No disc, compressed container, external-reference or master-table reader. |
| Geometry | Direct and indexed GX attributes, triangle lists, strips, fans and quads. Per-corner positions, normals and UV0. Shared joints and envelope palettes. | Up to four influences per vertex. No morph shapes, instanced children or render-time model-node corrections. |
| Texture | First texture per material, shared across materials when image and palette match. I4, I8, IA4, IA8, RGB565, RGB5A3, RGBA8, C4, C8, C14X2 and CMPR. | Approximate Unity shading. No TEV reconstruction, layered materials or animated textures. |
| Motion | Embedded and paired transform tracks. Sampled position, scale and quaternion rotation with rest values for missing axes. Bank clips start below the root. | Frame rate defaults to 60 and is adjustable. The optional Resolve Rest Pose setting evaluates the rig before mesh creation. Ordinary active RObj position, aim/up and orientation links can be baked (experimental). Supported one/two-segment IK chains can be baked experimentally. Deterministic RObj bytecode expressions can be baked experimentally. Native callbacks, random opcodes, angular limits, animated constraints, material animation, visibility and sound events are not implemented. Non-uniform parent scale and quaternion-flag joints can differ. |
| Records | Voice script offsets, signed choices and conditions. Mission units, waves and selected objective fields. Local catalog tables for Zoids, parts, projectiles, pilots and effects, with schema v2 JSON export and reference validation. | Unknown fields are left uninterpreted. Catalog values and mount mappings are not a complete gameplay reconstruction. No automatic catalog translation or general game decompiler. |

The reader rejects malformed table ranges and cycles. Individual unsupported polygons and motion packets produce warnings where recovery is possible. The per-file input limit is 128 MiB. Very large scenes can reach the vertex, texture or animation sampling budgets. Disabling textures, geometry or animation can help isolate a problem.

## Verification

Run the standalone format checks with .NET 8 from the repository root.

```sh
dotnet run --project Verification~/Smoke.csproj --configuration Release
```

Fixtures contain generated geometry and record values. `Verification~/fixture.py` describes the source HSD. Its Z64H counterpart was produced with the reference converter. `Verification~/samples.py` rebuilds the Package Manager sample. The texture checks compare non-aligned images against reference decoder results for all eleven formats.

The separate API workflow compiles the package and the EditMode test assembly with Unity 2022.3.22f1 managed references. To exercise Unity itself, install Unity Test Framework and add `"com.musafirex.zoidsvsiii2unity"` to the top-level `testables` array in your project's `Packages/manifest.json`. Run **Window > General > Test Runner > EditMode > ImporterTests**. Tests create and remove a unique temporary folder under Assets.

## References and credits

- Based on the Zoids VS. II decompilation by Jumar Macato [https://github.com/jmacato/ZoidsVSTwo](https://github.com/jmacato/ZoidsVSTwo).
- [TutelarS20/ZoidsPC at 8aa3c2cd](https://github.com/TutelarS20/ZoidsPC/tree/8aa3c2cddc622828884590ae578eade27bbe82c5) provided the format research. See [HSD layout](https://github.com/TutelarS20/ZoidsPC/blob/8aa3c2cddc622828884590ae578eade27bbe82c5/port/extract/hsd_schema.inc), [archive conversion](https://github.com/TutelarS20/ZoidsPC/blob/8aa3c2cddc622828884590ae578eade27bbe82c5/port/extract/hsd_convert.c), [record layouts](https://github.com/TutelarS20/ZoidsPC/blob/8aa3c2cddc622828884590ae578eade27bbe82c5/port/extract/raw_convert.c), [GX decoding](https://github.com/TutelarS20/ZoidsPC/blob/8aa3c2cddc622828884590ae578eade27bbe82c5/port/src/gx_texdecode.c), [joint animation](https://github.com/TutelarS20/ZoidsPC/blob/8aa3c2cddc622828884590ae578eade27bbe82c5/src/zoid/zoid_anim.cpp) and [upstream notice](https://github.com/TutelarS20/ZoidsPC/blob/8aa3c2cddc622828884590ae578eade27bbe82c5/NOTICE).
- [EMD2Unity](https://github.com/MusafirEx/EMD2Unity) and [Bress2Unity](https://github.com/MusafirEx/Bress2Unity) informed the UPM layout, importer settings, model sub-assets and preview workflow.

This is an unofficial file importer. All sample data is synthetic. No retail models, animations, textures, scripts, catalog exports or executables are distributed here.
