using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace ValheimHCMod.Core
{
    /// <summary>
    /// The server's own record of what each character last carried. It catches a removed seal and an older character
    /// save that was put back to recover items the character no longer had.
    /// </summary>
    public sealed class WorldInventoryStore
    {
        public sealed class Entry
        {
            public string PlayerName { get; internal set; } = string.Empty;
            public string UpdatedUtc { get; internal set; } = string.Empty;
            public long Session { get; internal set; }
            public long Sequence { get; internal set; }
            public InventorySnapshot Items { get; internal set; } = new InventorySnapshot();

            public bool IsNewerThan(InventorySeal seal)
            {
                return Session != seal.Session ? Session > seal.Session : Sequence > seal.Sequence;
            }
        }

        private readonly object _gate = new object();
        private readonly Dictionary<long, Entry> _entries = new Dictionary<long, Entry>();

        public string LedgerFilePath { get; }

        public WorldInventoryStore(string directoryPath, long worldUid)
        {
            LedgerFilePath = Path.Combine(directoryPath, $"inventories_{worldUid}.dat");
            LoadFromDisk();
        }

        public bool TryGet(long playerId, out Entry entry)
        {
            lock (_gate)
            {
                return _entries.TryGetValue(playerId, out entry!);
            }
        }

        /// <summary>Records what an accepted character carries and returns the number of the new session.</summary>
        /// <param name="sealedSession">Session of the seal the character came with, in case the ledger was lost.</param>
        public long BeginSession(long playerId, string playerName, InventorySnapshot items, long sealedSession = 0)
        {
            lock (_gate)
            {
                long previous = _entries.TryGetValue(playerId, out var entry) ? entry.Session : 0;
                long session = Math.Max(previous, sealedSession) + 1;
                Save(playerId, playerName, session, 0, items);
                return session;
            }
        }

        public void Record(long playerId, string playerName, InventorySeal seal)
        {
            lock (_gate)
            {
                if (!_entries.TryGetValue(playerId, out var entry) || !entry.IsNewerThan(seal))
                {
                    Save(playerId, playerName, seal.Session, seal.Sequence, seal.Items);
                }
            }
        }

        /// <summary>Drops a character's record, so what they carry at their next join becomes their first one.</summary>
        public void Forget(long playerId)
        {
            lock (_gate)
            {
                if (_entries.ContainsKey(playerId))
                {
                    Replace(playerId, null);
                }
            }
        }

        private void Save(long playerId, string playerName, long session, long sequence, InventorySnapshot items)
        {
            if (playerId == 0)
                return;

            Replace(playerId, new Entry
            {
                PlayerName = (playerName ?? string.Empty).Replace('|', '_').Replace('\r', ' ').Replace('\n', ' ').Trim(),
                UpdatedUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                Session = session,
                Sequence = sequence,
                Items = items
            });
        }

        /// <summary>Changes memory and disk together: if writing fails, memory goes back to what is on disk.</summary>
        private void Replace(long playerId, Entry? entry)
        {
            _entries.TryGetValue(playerId, out Entry? previous);
            Set(playerId, entry);
            try
            {
                PersistToDisk();
            }
            catch
            {
                Set(playerId, previous);
                throw;
            }
        }

        private void Set(long playerId, Entry? entry)
        {
            if (entry == null)
            {
                _entries.Remove(playerId);
            }
            else
            {
                _entries[playerId] = entry;
            }
        }

        private void LoadFromDisk()
        {
            if (!File.Exists(LedgerFilePath))
                return;

            foreach (string line in File.ReadAllLines(LedgerFilePath, Encoding.UTF8))
            {
                string[] parts = line.Trim().Split('|');
                if (line.StartsWith("#", StringComparison.Ordinal) || parts.Length != 6)
                    continue;

                if (long.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out long playerId) &&
                    long.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out long session) &&
                    long.TryParse(parts[4], NumberStyles.None, CultureInfo.InvariantCulture, out long sequence) &&
                    InventorySnapshot.TryParse(parts[5], out var items))
                {
                    _entries[playerId] = new Entry
                    {
                        PlayerName = parts[1],
                        UpdatedUtc = parts[2],
                        Session = session,
                        Sequence = sequence,
                        Items = items
                    };
                }
            }
        }

        private void PersistToDisk()
        {
            var sb = new StringBuilder();
            sb.AppendLine("# ValheimHCMod Inventory Ledger v1");
            sb.AppendLine("# Format: playerId|playerName|updatedUtc|session|save|itemId:quality:count,...");
            sb.AppendLine("# To accept whatever one player carries at their next join, stop the server and delete their line.");
            foreach (var pair in _entries)
            {
                Entry entry = pair.Value;
                sb.AppendLine(string.Join("|",
                    pair.Key.ToString(CultureInfo.InvariantCulture),
                    entry.PlayerName,
                    entry.UpdatedUtc,
                    entry.Session.ToString(CultureInfo.InvariantCulture),
                    entry.Sequence.ToString(CultureInfo.InvariantCulture),
                    entry.Items.ToText()));
            }
            AtomicFile.WriteAllText(LedgerFilePath, sb.ToString());
        }
    }
}
