# Changelog

## 0.1.0-preview.26 — 2026-12-22

- Catalog schema v2 preserves original names separately from future English translation, identifies reserved/placeholder rows from raw CP932 markers, and distinguishes valid mount pairs from default selection rules.
- Add per-reference status, all matching mount groups, and a validation summary covering default parts, special attack parts, projectiles, compatibility and effects. No runtime bone mapping is inferred.
- Add synthetic regression tests for both source byte orders and option flags.

## 0.1.0-preview.25 — 2026-12-22

- Add a read-only local Catalog Database window for unit, part, projectile, pilot and effect tables, with searchable IDs, linked default part/mount references, raw stats and JSON export.
- Validate record sizes, retain signed sentinel values and original IDs, and require source byte order evidence or an explicit selection.
- Add synthetic tests for both byte orders, table bounds, links and optional tables.

## 0.1.0-preview.24 — 2026-12-22

- Import standalone GX TPL containers as Texture2D assets using the existing GX pixel decoder.
- Add Embedded, TPL Variant and Custom Texture sources, automatic variant discovery and optional target material to the Material tab. Preserve other texture groups and existing material remaps.
- Add synthetic TPL decoding, malformed input and texture selection regression tests.

## 0.1.0-preview.23 — 2026-12-21

- Add native `.p_a` slider and motion parameter reader with model-header byte-order evidence, report Inspector and audit. Preserve raw bytes; do not apply runtime slider values automatically.
- Add synthetic endian tests.

## 0.1.0-preview.22 — 2026-12-21

- Add read-only TXT Decoder with UTF-8, UTF-16 BOM and CP932 support, original hex and bounded Console audit. Keep native TXT import and source bytes unchanged.
- Preserve whitespace and NUL separators; add text reader regression coverage.

## 0.1.0-preview.21 — 2026-12-21

- Apply ordinary HSD joint rotation limits 1–6 in the original constraint order (after aim/orientation and before expressions); report their count separately from IK limits.
- Preserve source Euler channels through descriptor pose and animation sampling, so per-axis expressions do not read an equivalent but different quaternion decomposition. Add a synthetic regression for the 180-degree ambiguity and a rotation limit, in both layouts.

## 0.1.0-preview.20 — 2026-12-21

- Decode inline RObj rotation limits; honor active second-joint IK bend limits 5/6 in rest pose and baked animation. Aim the second segment toward the actual effector and apply pole roll only when a pole reference exists.
- Include supported limit counts and values in the model report. Add synthetic limited-chain tests for both binary layouts.

## 0.1.0-preview.19 — 2026-12-21

- Distinguish catalog records marked 欠番 with no model code from unresolved model lookups. Keep the raw name, bytes and explicit byte-order diagnostic available.
- Add synthetic tests for reserved markers and model-bearing or unrelated records.

## 0.1.0-preview.18 — 2026-12-21

- Decode both catalog name fields as CP932/Shift-JIS with a Windows fallback when managed code pages are unavailable; normalize full-width Latin in the alternate name.
- Show both names, encoding status and original name field bytes in the PRM audit. Preserve unresolved or invalid sequences without substituting ASCII question marks.
- Add synthetic Japanese and full-width Latin decoding coverage.

## 0.1.0-preview.17 — 2026-12-21

- Resolve IDP PRM IDs against the user's local etc/n_Zoid.dat catalog (record stride 0x7FC). Display English name, model code and model asset reference; no roster is bundled.
- Infer IDP byte order from the mapped model DAT when available, and automatically assign IDP files only with validated catalog/model evidence. Explicit source order remains available.
- Report catalog lookup status and add a synthetic catalog/index mapping test.

## 0.1.0-preview.16 — 2026-12-21

- Add read-only native PRM control-parameter inspection, grouped by movement, ground modes, actions, camera mounts, and VS III extension fields.
- Resolve headerless PRM byte order from a matching model DAT header when available, otherwise require explicit selection; retain all original bytes in the JSON report.
- Automatically assign eligible model PRMs under zoid/ with verified sibling DAT headers. IDP and other PRMs can be assigned explicitly via Import Selected.
- Add synthetic endian and native-extension import tests. No game data is included.

## 0.1.0-preview.15 — 2026-12-21

- Skip material generation for source-hidden renderers by default; retain their geometry and hierarchy. Enable Import Hidden Materials to restore their material slots.
- Merge generated materials with identical tint and shared texture data/dimensions. Preserve distinct explicit external remaps. Disable Merge Equivalent Materials to retain source-material separation.
- Report visible renderer counts, merged material sources, skipped hidden slots and renderer-to-material bindings; extraction operates on the remaining generated material assets.
- Add synthetic EditMode regression tests for material sharing and hidden renderers.

## 0.1.0-preview.14 — 2026-12-21

- Add external editable material extraction and per-source-material remapping in the Material tab. Apply/Revert controls remap changes.
- Copy embedded textures to independent Texture2D assets during extraction; reuse existing files without overwriting them and retain generated fallback assets.
- Add a synthetic Unity EditMode regression test for extraction, preserved edits, remapping, and restoring fallback materials.

## 0.1.0-preview.13 — 2026-12-21

- Organize the DAT model inspector into Model, Rig, Animation and Material tabs with shared Apply/Revert controls.
- Expose Envelope Space in Rig, add searchable joint and clip lists, per-clip preview/selection and export, and generated material/texture references.
- Keep the preview.12 model, rig and clip import behavior unchanged; the voice/mission inspectors remain available.

## 0.1.0-preview.12 — 2026-12-21

- Apply the HSD envelope model-node matrix to single- and multi-influence vertices when the mesh owner is not a skeleton root. Keep the original inverse bind and animation hierarchy.
- Add Envelope Space modes: HSD Model Node (default), Legacy (preview.11), and All Bind Space (diagnostic). Missing or invalid skeleton metadata falls back to legacy.
- Audit mesh owner flags, palette types, owner-space offsets, and actual rest geometry from BakeMesh rather than relying on stored bounds.
- Owner-space matrices are evaluated at resolved rest time; animated owner-relative matrix changes are not yet represented dynamically.

## 0.1.0-preview.11 — 2026-12-21

- Resolve the descriptor rest pose before creating rigid and skinned meshes. Keep the original hierarchy and inverse-bind data.
- Reset each animation bake sample to original descriptor SRT instead of resolved prefab transforms to avoid double-solving.
- Report rest IK/expression results and inverse-bind translation/basis residuals before and after solving.

## 0.1.0-preview.10 — 2026-12-21

- Decode RObj expression descriptors and input references and bake deterministic bytecode into rotation, position and scale channels.
- Report decoded expressions and attempted/successful frame evaluations. Unsupported or invalid expressions retain the underlying transform.
- Random opcodes, native callbacks and angular limits remain unsupported.

## 0.1.0-preview.9 — 2026-12-21

- Bake supported one/two-segment IK chains from joint flags, descriptor lengths, endpoint and pole links, including mirrored axes and bend sign.
- Normalize aim vectors before quaternion construction to avoid zero-viewing-vector logs.
- Report recognized IK chains and covered joints; bytecode expressions and angular limits still require evaluation.

## 0.1.0-preview.8 — 2026-12-21

- Decode and report HSD RObj joint references and IK hints from native DAT skeletons.
- Bake supported ordinary joint position, aim/up and orientation links into Unity animation curves, with dependency and cycle checks.
- Preserve raw tracks for IK chains, expressions, limits and other unsupported constraint types. Full IK is not implemented in this preview.

## 0.1.0-preview.7 — 2026-12-20

- Refresh skinned mesh snapshots on each preview repaint so sampled bone transforms are reflected in the rendered geometry.
- Loop preview playback by default and open the selected animation clip directly from the preview menu.
- Audit visible mesh vertex movement separately from joint movement.

## 0.1.0-preview.6 — 2026-12-20

- Audit actual animation playback at five sample times in an isolated preview scene, reporting moving joints and invalid transforms.
- Add frame stepping and frame input to model preview.

## 0.1.0-preview.5 — 2026-12-20

- Add the selected model audit for texture, material and animation clip counts, duration, curve count and missing transform bindings.
- Include the resolved bank path and separate embedded and bank clip counts in import reports.
- Allow later small animation clips to import when an oversized clip exceeds the remaining sampling budget.

## 0.1.0-preview.4 — 2026-12-20

- Reuse decoded images and Unity texture sub-assets across materials sharing an image and palette.
- Charge the texture budget only for successful unique decodes and allow smaller textures after an oversized texture is skipped.
- Remove the redundant automatic reimport and include the source path in import warnings.
- Increment the importer version so existing assets reflect the texture changes.

## 0.1.0-preview.3 — 2026-12-20

- Automatically detect and import valid model DAT assets on addition, move and first Editor load, including existing assets.
- Skip animation banks, unrelated DAT files and other packages' importers.

## 0.1.0-preview.2 — 2026-12-20

- Import original model DAT files in place using a per-asset importer override, preserving their GUID.
- Preserve DAT filenames and animation bank names when importing from outside the project.
- Enable model Inspector settings, preview and clip export for DAT assets while retaining legacy ZVSDAT support.
- Cover native DAT import and bank pairing in the EditMode tests.

## 0.1.0-preview.1 — 2026-12-19

- Added an Editor-only UPM package for Unity 2022.3 with project-local import copies.
- Added HSD and Z64H model, mesh, envelope, material, texture and transform motion readers.
- Added automatic animation bank pairing, model preview, editable clip export and per-import reports.
- Added pilot voice script and mission inspectors with JSON output.
- Added the synthetic Reader Check sample, standalone reader checks, Unity API compilation and EditMode tests.
