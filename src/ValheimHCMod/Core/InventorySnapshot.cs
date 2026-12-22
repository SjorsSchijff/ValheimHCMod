using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace ValheimHCMod.Core
{
    /// <summary>
    /// How many of each item (per quality level) a character carries. Stacks are added together, so sorting,
    /// splitting and merging make no difference.
    /// </summary>
    public sealed class InventorySnapshot
    {
        private readonly Dictionary<(string ItemId, int Quality), long> _counts = new Dictionary<(string, int), long>();

        public static InventorySnapshot FromItems(IEnumerable<ItemOriginRecord> items)
        {
            var snapshot = new InventorySnapshot();
            foreach (var item in items)
            {
                snapshot.Add(ItemStampSigner.NormalizeItemId(item.CanonicalItemId), item.Quality, item.Stack);
            }
            return snapshot;
        }

        /// <summary>What a newly created character carries.</summary>
        public static InventorySnapshot StartingItems()
        {
            var snapshot = new InventorySnapshot();
            foreach (string itemId in OriginConstants.DefaultStartingPrefabs)
            {
                snapshot.Add(itemId, 1, 1);
            }
            return snapshot;
        }

        public long Count(string itemId, int quality)
        {
            return _counts.TryGetValue((itemId, quality), out long count) ? count : 0;
        }

        /// <summary>Items this inventory has more of than <paramref name="baseline"/>.</summary>
        public List<InventoryExtra> FindExtras(InventorySnapshot baseline)
        {
            return _counts
                .Where(entry => entry.Value > baseline.Count(entry.Key.ItemId, entry.Key.Quality))
                .OrderBy(entry => entry.Key.ItemId, StringComparer.Ordinal)
                .ThenBy(entry => entry.Key.Quality)
                .Select(entry => new InventoryExtra(
                    entry.Key.ItemId,
                    entry.Key.Quality,
                    entry.Value,
                    baseline.Count(entry.Key.ItemId, entry.Key.Quality)))
                .ToList();
        }

        /// <summary>Format: itemId:quality:count,... with item IDs escaped, so it never contains '|'.</summary>
        public string ToText()
        {
            var sb = new StringBuilder();
            foreach (var entry in _counts.OrderBy(e => e.Key.ItemId, StringComparer.Ordinal).ThenBy(e => e.Key.Quality))
            {
                if (sb.Length > 0) sb.Append(',');
                sb.Append(Uri.EscapeDataString(entry.Key.ItemId));
                sb.Append(':').Append(entry.Key.Quality.ToString(CultureInfo.InvariantCulture));
                sb.Append(':').Append(entry.Value.ToString(CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }

        public static bool TryParse(string text, out InventorySnapshot snapshot)
        {
            snapshot = new InventorySnapshot();
            if (string.IsNullOrEmpty(text))
                return true;

            foreach (string entry in text.Split(','))
            {
                string[] parts = entry.Split(':');
                if (parts.Length != 3 ||
                    !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int quality) ||
                    !long.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out long count))
                {
                    return false;
                }

                snapshot.Add(Uri.UnescapeDataString(parts[0]), quality, count);
            }
            return true;
        }

        private void Add(string itemId, int quality, long count)
        {
            _counts[(itemId, quality)] = Count(itemId, quality) + Math.Max(1, count);
        }
    }

    public sealed class InventoryExtra
    {
        public string ItemId { get; }
        public int Quality { get; }
        public long Count { get; }
        public long KnownCount { get; }
        public string DisplayName { get; set; }

        public InventoryExtra(string itemId, int quality, long count, long knownCount)
        {
            ItemId = itemId;
            Quality = quality;
            Count = count;
            KnownCount = knownCount;
            DisplayName = itemId;
        }

        public override string ToString()
        {
            string level = Quality > 1 ? $" (level {Quality})" : string.Empty;
            return $"{DisplayName}{level}: {Count} (allowed: {KnownCount})";
        }
    }
}
