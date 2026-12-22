using System.Collections.Generic;
using System.Globalization;
using ValheimHCMod.Core;

namespace ValheimHCMod
{
    public static class ItemStampHelper
    {
        public static string GetCanonicalItemId(ItemDrop.ItemData item)
        {
            if (item == null)
                return "unknown";

            if (item.m_dropPrefab != null && !string.IsNullOrWhiteSpace(item.m_dropPrefab.name))
            {
                return ItemStampSigner.NormalizeItemId(item.m_dropPrefab.name);
            }

            if (item.m_shared != null && !string.IsNullOrWhiteSpace(item.m_shared.m_name))
            {
                return ItemStampSigner.NormalizeItemId(item.m_shared.m_name);
            }

            return "unknown";
        }

        public static string GetDisplayName(ItemDrop.ItemData item)
        {
            if (item == null)
                return "Unknown Item";

            string raw = item.m_shared?.m_name ?? GetCanonicalItemId(item);
            if (Localization.instance != null && !string.IsNullOrEmpty(raw))
            {
                string localized = Localization.instance.Localize(raw);
                if (!string.IsNullOrWhiteSpace(localized))
                    return localized;
            }

            return raw;
        }

        public static bool TryReadStamp(ItemDrop.ItemData item, out long worldUid, out string signature)
        {
            worldUid = 0;
            signature = string.Empty;

            if (item?.m_customData == null)
                return false;

            if (!item.m_customData.TryGetValue(OriginConstants.CustomDataWorldIdKey, out string? worldStr))
                return false;

            if (!long.TryParse(worldStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out worldUid))
                return false;

            if (item.m_customData.TryGetValue(OriginConstants.CustomDataSignatureKey, out string? sig) && sig != null)
            {
                signature = sig;
            }

            return true;
        }

        public static void WriteStamp(ItemDrop.ItemData item, long worldUid, string signature)
        {
            if (item == null)
                return;

            if (item.m_customData == null)
            {
                item.m_customData = new Dictionary<string, string>();
            }

            item.m_customData[OriginConstants.CustomDataWorldIdKey] = worldUid.ToString(CultureInfo.InvariantCulture);
            item.m_customData[OriginConstants.CustomDataSignatureKey] = signature ?? string.Empty;
        }

        public static ItemOriginRecord ToOriginRecord(ItemDrop.ItemData item, int inventoryIndex)
        {
            bool hasStamp = TryReadStamp(item, out long stampedWorldUid, out string sig);
            return new ItemOriginRecord
            {
                InventoryIndex = inventoryIndex,
                CanonicalItemId = GetCanonicalItemId(item),
                DisplayName = GetDisplayName(item),
                CrafterId = item.m_crafterID,
                CrafterName = item.m_crafterName ?? string.Empty,
                Stack = item.m_stack,
                Quality = item.m_quality,
                HasWorldStamp = hasStamp,
                StampedWorldUid = stampedWorldUid,
                Signature = sig
            };
        }

        public static void SerializeRecords(ZPackage pkg, List<ItemOriginRecord> records)
        {
            pkg.Write(records.Count);
            foreach (var r in records)
            {
                pkg.Write(r.InventoryIndex);
                pkg.Write(r.CanonicalItemId ?? string.Empty);
                pkg.Write(r.DisplayName ?? string.Empty);
                pkg.Write(r.CrafterId);
                pkg.Write(r.CrafterName ?? string.Empty);
                pkg.Write(r.Stack);
                pkg.Write(r.Quality);
                pkg.Write(r.HasWorldStamp);
                pkg.Write(r.StampedWorldUid);
                pkg.Write(r.Signature ?? string.Empty);
            }
        }

        public static List<ItemOriginRecord> DeserializeRecords(ZPackage pkg)
        {
            int count = pkg.ReadInt();
            var list = new List<ItemOriginRecord>(count > 0 && count < 10000 ? count : 0);
            for (int i = 0; i < count; i++)
            {
                list.Add(new ItemOriginRecord
                {
                    InventoryIndex = pkg.ReadInt(),
                    CanonicalItemId = pkg.ReadString(),
                    DisplayName = pkg.ReadString(),
                    CrafterId = pkg.ReadLong(),
                    CrafterName = pkg.ReadString(),
                    Stack = pkg.ReadInt(),
                    Quality = pkg.ReadInt(),
                    HasWorldStamp = pkg.ReadBool(),
                    StampedWorldUid = pkg.ReadLong(),
                    Signature = pkg.ReadString()
                });
            }
            return list;
        }

        public static List<SkillEntry> BuildSkillEntries(Player? player)
        {
            var result = new List<SkillEntry>();
            Skills? skills = player?.GetSkills();
            if (skills?.m_skillData == null)
                return result;

            foreach (var kvp in skills.m_skillData)
            {
                if (kvp.Key == Skills.SkillType.None || kvp.Key == Skills.SkillType.All || kvp.Value == null)
                    continue;

                result.Add(new SkillEntry
                {
                    SkillTypeId = (int)kvp.Key,
                    SkillName = kvp.Key.ToString(),
                    Level = kvp.Value.m_level
                });
            }

            return result;
        }

        public static void SerializeSkills(ZPackage pkg, List<SkillEntry> skills)
        {
            pkg.Write(skills.Count);
            foreach (var s in skills)
            {
                pkg.Write(s.SkillTypeId);
                pkg.Write(s.SkillName ?? string.Empty);
                pkg.Write(s.Level);
            }
        }

        public static List<SkillEntry> DeserializeSkills(ZPackage pkg)
        {
            int count = pkg.ReadInt();
            var list = new List<SkillEntry>(count > 0 && count < 1000 ? count : 0);
            for (int i = 0; i < count; i++)
            {
                list.Add(new SkillEntry
                {
                    SkillTypeId = pkg.ReadInt(),
                    SkillName = pkg.ReadString(),
                    Level = pkg.ReadSingle()
                });
            }
            return list;
        }
    }
}
