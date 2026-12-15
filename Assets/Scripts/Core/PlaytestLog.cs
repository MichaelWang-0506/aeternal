using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace Aeternal.Core
{
    /// <summary>
    /// A local record of play for balancing: one JSON object per line in
    /// persistentDataPath/playtest-log.jsonl (a line per fight, card pick, bonus bought and run
    /// ended). Nothing leaves the machine; a tester sends the file by hand. A line that can't be
    /// written is dropped with a warning: logging never interrupts the game.
    /// <example><code>PlaytestLog.Write("fight", ("enemy", "Zeus"), ("won", true), ("rounds", 7));</code></example>
    /// </summary>
    public static class PlaytestLog
    {
        public const string FileName = "playtest-log.jsonl";

        /// <summary>Where the log is kept.</summary>
        public static string FilePath => Path.Combine(Application.persistentDataPath, FileName);

        /// <summary>Off: Write does nothing (the scripted playtest's own runs are not real play).</summary>
        public static bool Enabled = true;

        /// <summary>Appends one line: the event's kind, the time, then the fields in order.</summary>
        public static void Write(string kind, params (string key, object value)[] fields)
        {
            if (!Enabled) return;
            try
            {
                File.AppendAllText(FilePath, Line(kind, DateTime.UtcNow, fields) + "\n");
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[PlaytestLog] Could not write to {FilePath}: {e.Message}");
            }
        }

        /// <summary>The JSON line for an event (no file access).</summary>
        public static string Line(string kind, DateTime utc, params (string key, object value)[] fields)
        {
            var sb = new StringBuilder();
            sb.Append("{\"event\":").Append(Quote(kind));
            sb.Append(",\"utc\":").Append(Quote(utc.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture)));
            sb.Append(",\"build\":").Append(Quote(Application.version));
            foreach (var (key, value) in fields) sb.Append(',').Append(Quote(key)).Append(':').Append(Value(value));
            return sb.Append('}').ToString();
        }

        static string Value(object value)
        {
            switch (value)
            {
                case null: return "null";
                case bool b: return b ? "true" : "false";
                case string s: return Quote(s);
                case float f: return f.ToString("0.##", CultureInfo.InvariantCulture);
                case double d: return d.ToString("0.##", CultureInfo.InvariantCulture);
                case IEnumerable list:
                    var sb = new StringBuilder("[");
                    foreach (var item in list) sb.Append(sb.Length > 1 ? "," : "").Append(Value(item));
                    return sb.Append(']').ToString();
                default: return Convert.ToString(value, CultureInfo.InvariantCulture);
            }
        }

        static string Quote(string text)
        {
            var sb = new StringBuilder("\"");
            foreach (char c in text ?? "")
            {
                if (c == '"' || c == '\\') sb.Append('\\').Append(c);
                else if (c < ' ') sb.Append(' ');
                else sb.Append(c);
            }
            return sb.Append('"').ToString();
        }
    }
}
