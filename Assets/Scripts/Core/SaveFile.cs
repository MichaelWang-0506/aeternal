using System;
using System.IO;
using UnityEngine;

namespace Aeternal.Core
{
    /// <summary>
    /// How save files reach the disk (the run in RunSave, Chronus's bonuses in ChronusSave):
    /// written through a temporary file, with the last good save kept beside it as a backup,
    /// and a file that can't be read set aside instead of deleted.
    ///   name.json          the save
    ///   name.json.bak      the save before it; read when the save is missing or unreadable
    ///   name.json.tmp      a write in progress
    ///   name.json.damaged  the last save that could not be read, kept for recovery
    /// <example><code>bool ok = SaveFile.Write(path, json, IsValid);
    /// string json = SaveFile.Read(path, IsValid);   // null if neither the save nor its backup is good</code></example>
    /// </summary>
    public static class SaveFile
    {
        public const string BackupSuffix = ".bak", TempSuffix = ".tmp", DamagedSuffix = ".damaged";

        /// <summary>
        /// Replaces the save with text. The save it replaces becomes the backup if isValid
        /// accepts it (a damaged save never overwrites a good backup). Returns false, leaving the
        /// previous save and backup as they were, if the new text could not be written.
        /// </summary>
        public static bool Write(string path, string text, Func<string, bool> isValid)
        {
            try
            {
                string temp = path + TempSuffix;
                File.WriteAllText(temp, text);
                if (File.Exists(path))
                {
                    if (Good(path, isValid) != null) File.Copy(path, path + BackupSuffix, true);
                    File.Delete(path);
                }
                File.Move(temp, path);
                return true;
            }
            catch (Exception e)
            {
                Debug.LogError($"[SaveFile] Couldn't write {Path.GetFileName(path)}: {e.Message}");
                return false;
            }
        }

        /// <summary>
        /// The save's text, or its backup's when the save is missing or isValid rejects it (the
        /// rejected file is set aside as .damaged). Null when neither is good.
        /// </summary>
        public static string Read(string path, Func<string, bool> isValid)
        {
            string text = Good(path, isValid);
            if (text != null) return text;
            SetAside(path);
            string backup = Good(path + BackupSuffix, isValid);
            if (backup != null) Debug.LogWarning($"[SaveFile] {Path.GetFileName(path)} was missing or unreadable; using the save before it.");
            return backup;
        }

        /// <summary>Whether there is a save or a backup to read.</summary>
        public static bool Exists(string path) => File.Exists(path) || File.Exists(path + BackupSuffix);

        /// <summary>Removes the save, its backup and any unfinished write. A .damaged file stays.</summary>
        public static void Delete(string path)
        {
            foreach (string file in new[] { path, path + BackupSuffix, path + TempSuffix })
            {
                try
                {
                    if (File.Exists(file)) File.Delete(file);
                }
                catch (Exception e)
                {
                    Debug.LogError($"[SaveFile] Couldn't delete {Path.GetFileName(file)}: {e.Message}");
                }
            }
        }

        /// <summary>Moves the save out of the way as .damaged (replacing an older one), so it is neither read again nor lost.</summary>
        public static void SetAside(string path)
        {
            try
            {
                if (!File.Exists(path)) return;
                string kept = path + DamagedSuffix;
                if (File.Exists(kept)) File.Delete(kept);
                File.Move(path, kept);
                Debug.LogWarning($"[SaveFile] {Path.GetFileName(path)} could not be read; kept as {Path.GetFileName(kept)}.");
            }
            catch (Exception e)
            {
                Debug.LogError($"[SaveFile] Couldn't set {Path.GetFileName(path)} aside: {e.Message}");
            }
        }

        static string Good(string path, Func<string, bool> isValid)
        {
            try
            {
                if (!File.Exists(path)) return null;
                string text = File.ReadAllText(path);
                return isValid(text) ? text : null;
            }
            catch (Exception)
            {
                return null;
            }
        }
    }
}
