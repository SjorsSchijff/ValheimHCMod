using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace ValheimHCMod.Core
{
    /// <summary>
    /// Persists the last recorded skill levels per character ID on the server so players
    /// cannot train skills in a local world (e.g. on a training dummy) between sessions.
    /// </summary>
    public sealed class WorldSkillStore
    {
        private sealed class StoredPlayerRecord
        {
            public long PlayerId { get; set; }
            public string PlayerName { get; set; } = string.Empty;
            public string UpdatedUtc { get; set; } = string.Empty;
            public Dictionary<int, float> Skills { get; } = new Dictionary<int, float>();
        }

        private readonly object _gate = new object();
        private readonly string _directoryPath;
        private readonly long _worldUid;
        private readonly Dictionary<long, StoredPlayerRecord> _records = new Dictionary<long, StoredPlayerRecord>();

        public WorldSkillStore(string directoryPath, long worldUid)
        {
            if (string.IsNullOrWhiteSpace(directoryPath))
                throw new ArgumentException("Skill store directory cannot be empty.", nameof(directoryPath));

            _directoryPath = directoryPath;
            _worldUid = worldUid;
            LoadFromDisk();
        }

        public string LedgerFilePath => Path.Combine(_directoryPath, $"skills_{_worldUid}.dat");

        public bool TryGetSnapshot(long playerId, out Dictionary<int, float> skills)
        {
            lock (_gate)
            {
                if (_records.TryGetValue(playerId, out var rec))
                {
                    skills = new Dictionary<int, float>(rec.Skills);
                    return true;
                }

                skills = new Dictionary<int, float>();
                return false;
            }
        }

        public void SaveSnapshot(long playerId, string playerName, IEnumerable<SkillEntry> skills)
        {
            if (playerId == 0)
                return;

            lock (_gate)
            {
                if (!_records.TryGetValue(playerId, out var rec))
                {
                    rec = new StoredPlayerRecord { PlayerId = playerId };
                    _records[playerId] = rec;
                }

                rec.PlayerName = SanitizeField(playerName);
                rec.UpdatedUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
                rec.Skills.Clear();

                if (skills != null)
                {
                    foreach (var s in skills)
                    {
                        if (s == null || s.SkillTypeId == 0)
                            continue;

                        // Also maps NaN to 0, which would otherwise defeat every later comparison.
                        float clamped = s.Level > 0f ? s.Level : 0f;
                        rec.Skills[s.SkillTypeId] = clamped;
                    }
                }

                PersistToDiskLocked();
            }
        }

        private void LoadFromDisk()
        {
            lock (_gate)
            {
                _records.Clear();
                string path = LedgerFilePath;
                if (!File.Exists(path))
                    return;

                foreach (string rawLine in File.ReadAllLines(path, Encoding.UTF8))
                {
                    string line = rawLine.Trim();
                    if (string.IsNullOrEmpty(line) || line.StartsWith("#", StringComparison.Ordinal))
                        continue;

                    string[] parts = line.Split('|');
                    if (parts.Length < 4)
                        continue;

                    if (!long.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out long playerId) || playerId == 0)
                        continue;

                    var rec = new StoredPlayerRecord
                    {
                        PlayerId = playerId,
                        PlayerName = parts[1],
                        UpdatedUtc = parts[2]
                    };

                    if (!string.IsNullOrWhiteSpace(parts[3]))
                    {
                        string[] pairs = parts[3].Split(',');
                        foreach (string pair in pairs)
                        {
                            int eq = pair.IndexOf('=');
                            if (eq <= 0 || eq >= pair.Length - 1)
                                continue;

                            string keyStr = pair.Substring(0, eq);
                            string valStr = pair.Substring(eq + 1);

                            if (int.TryParse(keyStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out int skillId) &&
                                float.TryParse(valStr, NumberStyles.Float, CultureInfo.InvariantCulture, out float level))
                            {
                                rec.Skills[skillId] = level;
                            }
                        }
                    }

                    _records[playerId] = rec;
                }
            }
        }

        private void PersistToDiskLocked()
        {
            Directory.CreateDirectory(_directoryPath);

            var sb = new StringBuilder();
            sb.AppendLine("# ValheimHCMod Skill Ledger v1");
            sb.AppendLine("# Format: playerId|playerName|updatedUtc|skillTypeId=level,...");

            foreach (var rec in _records.Values)
            {
                sb.Append(rec.PlayerId.ToString(CultureInfo.InvariantCulture));
                sb.Append('|');
                sb.Append(SanitizeField(rec.PlayerName));
                sb.Append('|');
                sb.Append(rec.UpdatedUtc);
                sb.Append('|');

                bool first = true;
                foreach (var kvp in rec.Skills)
                {
                    if (!first) sb.Append(',');
                    first = false;
                    sb.Append(kvp.Key.ToString(CultureInfo.InvariantCulture));
                    sb.Append('=');
                    // G9 round-trips floats exactly, which SkillLevelTolerance = 0 relies on.
                    sb.Append(kvp.Value.ToString("G9", CultureInfo.InvariantCulture));
                }
                sb.AppendLine();
            }

            string targetPath = LedgerFilePath;
            string tempPath = targetPath + ".tmp";
            File.WriteAllText(tempPath, sb.ToString(), Encoding.UTF8);

            // Replace atomically: losing the ledger would lock out every player with trained skills.
            if (File.Exists(targetPath))
            {
                File.Replace(tempPath, targetPath, null);
            }
            else
            {
                File.Move(tempPath, targetPath);
            }
        }

        private static string SanitizeField(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return "Unknown";

            return value!.Replace("|", "_").Replace("\r", string.Empty).Replace("\n", string.Empty).Trim();
        }
    }
}
