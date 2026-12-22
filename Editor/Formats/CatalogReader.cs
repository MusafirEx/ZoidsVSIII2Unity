using System;
using System.IO;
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
        public bool active;
    }

    [Serializable]
    internal sealed class CatalogUnit
    {
        public int id, price, sellPrice, health, armor, speed, turn, defaultColor, radarRange, searchRange;
        public string name, englishName, modelCode, nameHex, englishHex, encoding;
        public bool reserved, empty;
        public CatalogMount[] defaultParts;
        public int superAttackSlot, superAttackPartId, fly;
        public int[] pointFlags, weaponPoints, mountParts, attackDamage;
    }

    [Serializable]
    internal sealed class CatalogPart
    {
        public int id, price, sellPrice, flags, category, armorBonus, power, range, ammo,
            radarRangeBonus, markerCount, rate, contactDamage, hitEffect, speedBonus, searchRangeBonus, turnBonus, icon;
        public string name, englishName, modelCode, nameHex, englishHex, encoding;
        public int[] bulletIds, compatibleZoidIds;
        public bool empty;
    }

    [Serializable]
    internal sealed class CatalogProjectile
    {
        public int id, damage, speed, kind, traceRate, zoidHit, hitEffect, fireEffect, soundId, turnAngle;
        public string modelCode;
    }

    [Serializable]
    internal sealed class CatalogPilot
    {
        public int id, meleePowerBonus, bulletPowerBonus, turnBonus;
        public string name, nameHex, encoding;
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
    internal sealed class CatalogDatabase
    {
        public int schemaVersion = 1;
        public string sourceOrder;
        public CatalogUnit[] zoids;
        public CatalogPart[] parts;
        public CatalogProjectile[] projectiles;
        public CatalogPilot[] pilots;
        public CatalogEffect[] effects;

        internal CatalogPart FindPart(int id) => id > 0 && id < parts.Length ? parts[id] : null;
        internal CatalogProjectile FindProjectile(int id) => id > 0 && id < projectiles.Length ? projectiles[id] : null;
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
            return new CatalogDatabase
            {
                sourceOrder = order.ToString(),
                zoids = Records(zoids, UnitSize, little, Unit),
                parts = Records(parts, PartSize, little, Part),
                projectiles = Records(projectiles, ProjectileSize, little, Projectile),
                pilots = pilots == null ? Array.Empty<CatalogPilot>() : Records(pilots, PilotSize, little, Pilot),
                effects = effects == null ? Array.Empty<CatalogEffect>() : Records(effects, EffectSize, little, Effect)
            };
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

        private static CatalogUnit Unit(byte[] bytes, BinaryData r, int id)
        {
            var text = PrmCatalog.ReadRecord(bytes);
            var mounts = new CatalogMount[10];
            for (int i = 0; i < mounts.Length; i++)
            {
                int part = r.I16(0x74 + i * 2), slot = r.I16(0x88 + i * 2);
                mounts[i] = new CatalogMount { index = i, partId = part, mountSlot = slot,
                    pointFlag = r.I16(0xAC + i * 2), colorId = r.U8(0x7D3 + i),
                    active = part > 0 && slot >= 0 && slot < 28 };
            }
            return new CatalogUnit
            {
                id = id, name = text.name, englishName = text.english, modelCode = text.model,
                nameHex = text.nameHex, englishHex = text.englishHex, encoding = text.encodingStatus,
                reserved = text.unusedSlot, empty = string.IsNullOrEmpty(text.name) &&
                    string.IsNullOrEmpty(text.english) && string.IsNullOrEmpty(text.model),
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
                id = id, name = name, englishName = english, modelCode = model,
                nameHex = Hex(bytes, 0, 0x33), englishHex = Hex(bytes, 0x33, 0x15),
                encoding = primary + "; " + alternate,
                empty = string.IsNullOrEmpty(name) && string.IsNullOrEmpty(english) && string.IsNullOrEmpty(model),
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
            return new CatalogPilot { id = id, name = name, nameHex = Hex(bytes, 0, 0x20),
                encoding = encoding, meleePowerBonus = r.I16(0x20), bulletPowerBonus = r.I16(0x22), turnBonus = r.I16(0x24) };
        }

        private static CatalogEffect Effect(byte[] bytes, BinaryData r, int id) => new CatalogEffect
        {
            id = id, code = ModelCode(bytes, 0), wordsAt08 = Shorts(r, 8, 4)
        };
    }
}
