using System;
using System.Collections.Generic;

namespace ValheimHCMod.Installer
{
    /// <summary>Parses RULES.txt: "* title" lines followed by their explanation, "#" for comments.</summary>
    public static class RuleText
    {
        public static List<KeyValuePair<string, string>> Parse(string text)
        {
            var rules = new List<KeyValuePair<string, string>>();
            foreach (string raw in text.Split('\n'))
            {
                string line = raw.Trim().TrimStart('\uFEFF');
                if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal))
                    continue;

                if (line.StartsWith("*", StringComparison.Ordinal))
                {
                    rules.Add(new KeyValuePair<string, string>(line.Substring(1).Trim(), string.Empty));
                }
                else if (rules.Count > 0)
                {
                    KeyValuePair<string, string> last = rules[rules.Count - 1];
                    rules[rules.Count - 1] = new KeyValuePair<string, string>(last.Key, (last.Value + " " + line).Trim());
                }
            }

            return rules;
        }
    }
}
