using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using static MusafirEx.ZoidsVSIII2Unity.BinaryData;

namespace MusafirEx.ZoidsVSIII2Unity
{
    // Inspect user's local fixed-record tables only. IDs are original record
    // indices, including empty/reserved records. No game data is bundled.
    [Serializable]
    internal sealed class CatalogMount
    {
        public int index, partId, mountSlot, pointFlag, colorId;
        public bool hasValidMount, selectedByDefaultRule;
        public string partReferenceStatus, mountGroupStatus;
        public int[] mountGroupIndices;
    }

    [Serializable]
    internal sealed class CatalogUnit
    {
        public int id, price, sellPrice, health, armor, speed, turn, defaultColor, radarRange, searchRange;
        public string primaryName, alternateName, englishName = "", modelCode, primaryNameHex, alternateNameHex, encoding, recordStatus;
        public bool reserved, placeholder, empty, hasModelCode;
        public CatalogMount[] defaultParts;
        public int superAttackSlot, superAttackPartId, fly;
        public string specialAttackReferenceStatus;
        public int[] pointFlags, weaponPoints, mountParts, attackDamage;
    }

    [Serializable]
    internal sealed class CatalogPart
    {
        public int id, price, sellPrice, flags, category, armorBonus, power, range, ammo,
            radarRangeBonus, markerCount, rate, contactDamage, hitEffect, speedBonus, searchRangeBonus, turnBonus, icon;
        public string primaryName, alternateName, englishName = "", modelCode, primaryNameHex, alternateNameHex, encoding, recordStatus;
        public int[] bulletIds, compatibleZoidIds;
        public string[] bulletReferenceStatus, compatibilityReferenceStatus;
        public bool empty, hasModelCode;
        public string hitEffectReferenceStatus;
    }

    [Serializable]
    internal sealed class CatalogProjectile
    {
        public int id, damage, speed, kind, traceRate, zoidHit, hitEffect, fireEffect, soundId, turnAngle;
        public string modelCode, hitEffectReferenceStatus, fireEffectReferenceStatus;
    }

    [Serializable]
    internal sealed class CatalogPilot
    {
        public int id, meleePowerBonus, bulletPowerBonus, turnBonus;
        public string primaryName, englishName = "", primaryNameHex, encoding;
    }

    [Serializable]
    internal sealed class CatalogEffect
    {
        public int id;
        public string code;
        // The remaining fields need further semantic verification.
        public int[] wordsAt08;
    }

    [Serializable]
    internal sealed class CatalogIssue
    {
        public string table, code;
        public int recordId, index, relatedId;
    }

    [Serializable]
    internal sealed class CatalogValidation
    {
        public int unitRows, namedModelUnits, namedNoModelUnits, reservedUnits, reservedWithModelUnits, placeholderUnits, emptyUnits;
        public int partRows, emptyParts, projectileRows, pilotRows, effectRows, uniqueUnitModelCodes;
        public int defaultPartReferences, unresolvedDefaultPartReferences, invalidMountSlots;
        public int standardSelections, optionCandidates, optionSelections, optionNotSelected, additionalOptionFlagUnits;
        public int namedModelStandardSelections, namedModelOptionSelections, missingMountGroupMappings, multipleMountGroupMappings;
        public int specialAttackReferences, unresolvedSpecialAttackReferences, projectileReferences, unresolvedProjectileReferences;
        public int compatibilityReferences, unresolvedCompatibilityReferences, compatibilityReferencesToMarkedUnits;
        public int effectReferences, unresolvedEffectReferences, unverifiedEffectReferences;
        public CatalogIssue[] issues;
        public int omittedIssues;
    }

    [Serializable]
    internal sealed class CatalogDatabase
    {
        public int schemaVersion = 2;
        public string dataOrigin = "originalDat", translationStatus = "notTranslated";
        public CatalogValidation validation;
        public string sourceOrder;
        public CatalogUnit[] zoids;
        public CatalogPart[] parts;
        public CatalogProjectile[] projectiles;
        public CatalogPilot[] pilots;
        public CatalogEffect[] effects;

        internal CatalogPart FindPart(int id) => id > 0 && id < parts.Length && !parts[id].empty ? parts[id] : null;
        internal CatalogProjectile FindProjectile(int id) => id > 0 && id < projectiles.Length ? projectiles[id] : null;

        // Reference validity is distinct from the default-selection rule and
        // from actual runtime equipment. Keep every original slot and sentinel.
        private string PartStatus(int id) => id <= 0 ? "notPositive" :
            id >= parts.Length ? "outOfRange" : parts[id].empty ? "emptyTarget" : "resolved";
        private string ProjectileStatus(int id) => id <= 0 ? "notPositive" :
            id >= projectiles.Length ? "outOfRange" :
            string.IsNullOrEmpty(projectiles[id].modelCode) ? "blankCode" : "resolved";
        private string CompatibilityStatus(int id) => id == -1 ? "sentinel" :
            id < 0 || id >= zoids.Length ? "outOfRange" :
            zoids[id].empty ? "emptyTarget" :
            zoids[id].reserved || zoids[id].placeholder ? "markedTarget" : "resolved";
        private string EffectStatus(int id) => id <= 0 ? "notPositive" :
            effects.Length == 0 ? "notVerified" :
            id >= effects.Length ? "outOfRange" :
            string.IsNullOrEmpty(effects[id].code) ? "blankCode" : "resolved";

        internal void Validate()
        {
            var v = new CatalogValidation
            {
                unitRows = zoids.Length, namedModelUnits = zoids.Count(z => z.recordStatus == "namedModel"),
                namedNoModelUnits = zoids.Count(z => z.recordStatus == "namedNoModel"),
                reservedUnits = zoids.Count(z => z.reserved), reservedWithModelUnits = zoids.Count(z => z.reserved && z.hasModelCode),
                placeholderUnits = zoids.Count(z => z.placeholder && !z.reserved), emptyUnits = zoids.Count(z => z.recordStatus == "empty"),
                partRows = parts.Length, emptyParts = parts.Count(p => p.empty), projectileRows = projectiles.Length,
                pilotRows = pilots.Length, effectRows = effects.Length,
                uniqueUnitModelCodes = zoids.Where(z => z.hasModelCode).Select(z => z.modelCode).Distinct(StringComparer.OrdinalIgnoreCase).Count()
            };
            var issues = new List<CatalogIssue>();
            void Issue(string table, int id, int index, int relatedId, string code)
            {
                if (issues.Count >= 512) { v.omittedIssues++; return; }
                issues.Add(new CatalogIssue { table = table, recordId = id, index = index, relatedId = relatedId, code = code });
            }
            string CheckEffect(string table, int recordId, int index, int id)
            {
                string status = EffectStatus(id);
                if (id > 0)
                {
                    v.effectReferences++;
                    if (status == "notVerified") v.unverifiedEffectReferences++;
                    else if (status != "resolved")
                    { v.unresolvedEffectReferences++; Issue(table, recordId, index, id, "effect:" + status); }
                }
                return status;
            }

            foreach (var z in zoids)
            {
                bool named = z.recordStatus == "namedModel";
                if (z.pointFlags[10] == 1 || z.pointFlags[11] == 1) v.additionalOptionFlagUnits++;
                foreach (var mount in z.defaultParts)
                {
                    mount.partReferenceStatus = PartStatus(mount.partId);
                    mount.selectedByDefaultRule = mount.hasValidMount && mount.partReferenceStatus == "resolved" &&
                        (mount.index < 8 || mount.pointFlag == 1);
                    mount.mountGroupIndices = mount.index < 8 && mount.hasValidMount
                        ? Enumerable.Range(0, z.mountParts.Length).Where(i => z.mountParts[i] == mount.partId).ToArray()
                        : Array.Empty<int>();
                    mount.mountGroupStatus = mount.index >= 8 || !mount.hasValidMount ? "notApplicable" :
                        mount.mountGroupIndices.Length == 0 ? "missing" :
                        mount.mountGroupIndices.Length == 1 ? "matched" : "multiple";
                    if (mount.partId <= 0) continue;
                    v.defaultPartReferences++;
                    if (mount.partReferenceStatus != "resolved")
                    { v.unresolvedDefaultPartReferences++; Issue("zoids", z.id, mount.index, mount.partId, "part:" + mount.partReferenceStatus); }
                    if (!mount.hasValidMount)
                    { v.invalidMountSlots++; Issue("zoids", z.id, mount.index, mount.mountSlot, "invalidMountSlot"); }
                    if (mount.mountGroupStatus == "missing")
                    { v.missingMountGroupMappings++; Issue("zoids", z.id, mount.index, mount.partId, "missingMountGroup"); }
                    if (mount.mountGroupStatus == "multiple")
                    { v.multipleMountGroupMappings++; Issue("zoids", z.id, mount.index, mount.partId, "multipleMountGroups"); }
                    if (mount.index < 8 && mount.selectedByDefaultRule)
                    { v.standardSelections++; if (named) v.namedModelStandardSelections++; }
                    else if (mount.index >= 8 && mount.hasValidMount)
                    {
                        v.optionCandidates++;
                        if (mount.selectedByDefaultRule)
                        { v.optionSelections++; if (named) v.namedModelOptionSelections++; }
                        else v.optionNotSelected++;
                    }
                }
                z.specialAttackReferenceStatus = PartStatus(z.superAttackPartId);
                if (z.superAttackPartId > 0)
                {
                    v.specialAttackReferences++;
                    if (z.superAttackSlot < 0 || z.superAttackSlot >= 28)
                        z.specialAttackReferenceStatus = "invalidMountSlot";
                    if (z.specialAttackReferenceStatus != "resolved")
                    { v.unresolvedSpecialAttackReferences++; Issue("zoids", z.id, -1, z.superAttackPartId, "specialAttack:" + z.specialAttackReferenceStatus); }
                }
            }
            foreach (var p in parts)
            {
                p.bulletReferenceStatus = p.bulletIds.Select(ProjectileStatus).ToArray();
                p.compatibilityReferenceStatus = p.compatibleZoidIds.Select(CompatibilityStatus).ToArray();
                for (int i = 0; i < p.bulletIds.Length; i++)
                    if (p.bulletIds[i] > 0)
                    {
                        v.projectileReferences++;
                        if (p.bulletReferenceStatus[i] != "resolved")
                        { v.unresolvedProjectileReferences++; Issue("parts", p.id, i, p.bulletIds[i], "projectile:" + p.bulletReferenceStatus[i]); }
                    }
                for (int i = 0; i < p.compatibleZoidIds.Length; i++)
                {
                    if (p.compatibleZoidIds[i] == -1) continue;
                    v.compatibilityReferences++;
                    string status = p.compatibilityReferenceStatus[i];
                    if (status == "markedTarget") v.compatibilityReferencesToMarkedUnits++;
                    else if (status != "resolved")
                    { v.unresolvedCompatibilityReferences++; Issue("parts", p.id, i, p.compatibleZoidIds[i], "compatibility:" + status); }
                }
                p.hitEffectReferenceStatus = CheckEffect("parts", p.id, 0, p.hitEffect);
            }
            foreach (var p in projectiles)
            {
                p.hitEffectReferenceStatus = CheckEffect("projectiles", p.id, 0, p.hitEffect);
                p.fireEffectReferenceStatus = CheckEffect("projectiles", p.id, 1, p.fireEffect);
            }
            v.issues = issues.ToArray();
            validation = v;
        }

    }

    internal static class CatalogReader
    {
        internal const int UnitSize = 0x7FC, PartSize = 0x124, ProjectileSize = 0x4C,
            PilotSize = 0x68, EffectSize = 0x1A;
        private const int MaxRecords = 8192;

        internal static CatalogDatabase Read(byte[] zoids, byte[] parts, byte[] projectiles,
            byte[] pilots, byte[] effects, SourceOrder order)
        {
            Require(order == SourceOrder.GameCube || order == SourceOrder.ZoidsPC,
                "Catalogs have no byte-order header. Choose GameCube or ZoidsPC.");
            bool little = order == SourceOrder.ZoidsPC;
            var database = new CatalogDatabase
            {
                sourceOrder = order.ToString(),
                zoids = Records(zoids, UnitSize, little, Unit),
                parts = Records(parts, PartSize, little, Part),
                projectiles = Records(projectiles, ProjectileSize, little, Projectile),
                pilots = pilots == null ? Array.Empty<CatalogPilot>() : Records(pilots, PilotSize, little, Pilot),
                effects = effects == null ? Array.Empty<CatalogEffect>() : Records(effects, EffectSize, little, Effect)
            };
            database.Validate();
            return database;
        }

        private static T[] Records<T>(byte[] bytes, int size, bool little, Func<byte[], BinaryData, int, T> decode)
        {
            Require(bytes != null && bytes.Length > 0 && bytes.Length % size == 0 &&
                bytes.Length / size <= MaxRecords, $"Invalid table length for 0x{size:X} records.");
            var result = new T[bytes.Length / size];
            for (int id = 0; id < result.Length; id++)
            {
                var record = new byte[size];
                Buffer.BlockCopy(bytes, id * size, record, 0, size);
                result[id] = decode(record, new BinaryData(record, little), id);
            }
            return result;
        }

        private static int[] Shorts(BinaryData r, int offset, int count)
        {
            var result = new int[count];
            for (int i = 0; i < count; i++) result[i] = r.I16(offset + i * 2);
            return result;
        }

        private static string Name(byte[] bytes, int offset, int length, out string status)
        {
            int count = 0;
            while (count < length && bytes[offset + count] != 0) count++;
            return PrmCatalog.DecodeCp932(bytes, offset, count, out status).Trim();
        }

        private static string ModelCode(byte[] bytes, int offset)
        {
            int count = 0;
            while (count < 8 && bytes[offset + count] != 0) count++;
            return Encoding.ASCII.GetString(bytes, offset, count).Trim();
        }

        private static string Hex(byte[] bytes, int offset, int length) =>
            BitConverter.ToString(bytes, offset, length).Replace("-", "");

        // Match the CP932 placeholder marker in the primary name, without relying
        // on the platform's optional CP932 decoder.
        private static bool HasPlaceholderMarker(byte[] bytes)
        {
            byte[] marker = { 0x83, 0x5D, 0x83, 0x43, 0x83, 0x68, 0x95, 0xE5, 0x8F, 0x57, 0x92, 0x86 };
            int end = Array.IndexOf(bytes, (byte)0, 0, 0x1F);
            if (end < 0) end = 0x1F;
            for (int i = 0; i <= end - marker.Length; i += 2)
            {
                bool matches = true;
                for (int j = 0; j < marker.Length; j++) if (bytes[i + j] != marker[j]) { matches = false; break; }
                if (matches) return true;
            }
            return false;
        }

        private static CatalogUnit Unit(byte[] bytes, BinaryData r, int id)
        {
            var text = PrmCatalog.ReadRecord(bytes);
            var mounts = new CatalogMount[10];
            for (int i = 0; i < mounts.Length; i++)
            {
                int part = r.I16(0x74 + i * 2), slot = r.I16(0x88 + i * 2);
                mounts[i] = new CatalogMount { index = i, partId = part, mountSlot = slot,
                    pointFlag = r.I16(0xAC + i * 2), colorId = r.U8(0x7D3 + i),
                    hasValidMount = part > 0 && slot >= 0 && slot < 28 };

            }
            bool reserved = PrmCatalog.IsUnusedName(bytes);
            bool placeholder = HasPlaceholderMarker(bytes);
            bool empty = bytes[0] == 0 && bytes[0x1F] == 0 && bytes[0x48] == 0;
            bool hasModel = !string.IsNullOrEmpty(text.model);
            return new CatalogUnit
            {
                id = id, primaryName = text.name, alternateName = text.english, modelCode = text.model,
                primaryNameHex = text.nameHex, alternateNameHex = text.englishHex, encoding = text.encodingStatus,
                reserved = reserved, placeholder = placeholder, empty = empty, hasModelCode = hasModel,
                recordStatus = reserved ? (hasModel ? "reservedWithModel" : "reserved") : placeholder ? "placeholder" :
                    empty ? "empty" : hasModel ? "namedModel" : "namedNoModel",
                price = r.I32(0x50), sellPrice = r.I32(0x54), health = r.I16(0x66),
                armor = r.I16(0x68), speed = r.I16(0x6A), defaultParts = mounts,
                superAttackSlot = r.I16(0x9C), superAttackPartId = r.I16(0x9E),
                pointFlags = Shorts(r, 0xAC, 12), attackDamage = Shorts(r, 0x756, 12),
                turn = r.I16(0x79E), defaultColor = r.I16(0x7A2), radarRange = r.I16(0x7A4),
                searchRange = r.I16(0x7A6), weaponPoints = Shorts(r, 0x7AA, 10),
                mountParts = Shorts(r, 0x7BE, 10), fly = r.U8(0x7D2)
            };
        }

        private static CatalogPart Part(byte[] bytes, BinaryData r, int id)
        {
            string name = Name(bytes, 0, 0x33, out string primary);
            string english = Name(bytes, 0x33, 0x15, out string alternate).Normalize(NormalizationForm.FormKC);
            string model = ModelCode(bytes, 0x48);
            return new CatalogPart
            {
                id = id, primaryName = name, alternateName = english, modelCode = model,
                primaryNameHex = Hex(bytes, 0, 0x33), alternateNameHex = Hex(bytes, 0x33, 0x15),
                encoding = primary + "; " + alternate,
                empty = bytes[0] == 0 && bytes[0x33] == 0 && bytes[0x48] == 0,
                hasModelCode = !string.IsNullOrEmpty(model),
                recordStatus = bytes[0] == 0 && bytes[0x33] == 0 && bytes[0x48] == 0 ? "empty" :
                    string.IsNullOrEmpty(model) ? "namedNoModel" : "namedModel",
                price = r.I32(0x50), sellPrice = r.I32(0x54), bulletIds = new[] { r.I32(0x5C), r.I32(0x60) },
                flags = r.I32(0x64), category = r.I16(0x68), armorBonus = r.I16(0x6A), power = r.I16(0x6C),
                range = r.I16(0x6E), ammo = r.I16(0x70), radarRangeBonus = r.I16(0x72),
                markerCount = r.I16(0x74), rate = r.I16(0x76), contactDamage = r.I16(0x78),
                compatibleZoidIds = Shorts(r, 0xB4, 12), hitEffect = r.I16(0xE0),
                speedBonus = r.I16(0xE6), searchRangeBonus = r.I16(0xE8),
                turnBonus = r.I16(0xEA), icon = r.I16(0xFA)
            };
        }

        private static CatalogProjectile Projectile(byte[] bytes, BinaryData r, int id) => new CatalogProjectile
        {
            id = id, modelCode = ModelCode(bytes, 0), damage = r.I32(0x08), speed = r.I16(0x0C),
            kind = r.I16(0x12), traceRate = r.I16(0x16), zoidHit = r.I16(0x1A),
            hitEffect = r.I16(0x1C), fireEffect = r.I16(0x1E), soundId = r.I16(0x20), turnAngle = r.I16(0x28)
        };

        private static CatalogPilot Pilot(byte[] bytes, BinaryData r, int id)
        {
            string name = Name(bytes, 0, 0x20, out string encoding);
            return new CatalogPilot { id = id, primaryName = name, primaryNameHex = Hex(bytes, 0, 0x20),
                encoding = encoding, meleePowerBonus = r.I16(0x20), bulletPowerBonus = r.I16(0x22), turnBonus = r.I16(0x24) };
        }

        private static CatalogEffect Effect(byte[] bytes, BinaryData r, int id) => new CatalogEffect
        {
            id = id, code = ModelCode(bytes, 0), wordsAt08 = Shorts(r, 8, 4)
        };
    }
}
