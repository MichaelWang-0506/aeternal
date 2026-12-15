using System;
using System.IO;
using UnityEngine;

namespace Aeternal.Core
{
    /// <summary>
    /// Carries saves over a change of the game's name or studio name. Unity keeps saves under
    /// &lt;company&gt;/&lt;product&gt;, so renaming either would leave the run and Chronus's progress behind
    /// in the old folder. Before anything reads a save, files found in an old folder are copied
    /// into the new one, unless the new one already has that file. The old folder is left as it
    /// is. Only the released game does this (ReleaseProductName): the scripted playtest's own
    /// profile must stay empty.
    /// </summary>
    public static class SaveMigration
    {
        /// <summary>The product name the released game runs under.</summary>
        public const string ReleaseProductName = "Aeternal";

        /// <summary>Folders the game has saved to before, relative to today's save folder.</summary>
        static readonly string[] LegacyFolders =
        {
            "../Card Game",                    // same company, the project's first product name
            "../../DefaultCompany/Card Game",  // before the studio name was set
        };

        static readonly string[] SaveFiles = { "run.json", "chronus.json" };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Run()
        {
            if (Application.productName != ReleaseProductName) return;
            foreach (string legacy in LegacyFolders)
            {
                int copied = Migrate(Path.GetFullPath(Path.Combine(Application.persistentDataPath, legacy)), Application.persistentDataPath);
                if (copied > 0) Debug.Log($"[SaveMigration] Carried {copied} save file(s) over from {legacy}.");
            }
        }

        /// <summary>
        /// Copies each save file (and its backups, e.g. run.json.bak) from one folder to another
        /// where the target has no file of that name. Returns how many were copied; 0 if the old
        /// folder is missing, is the same folder, or a copy fails.
        /// </summary>
        public static int Migrate(string from, string to)
        {
            int copied = 0;
            try
            {
                if (!Directory.Exists(from) || Path.GetFullPath(from) == Path.GetFullPath(to)) return 0;
                Directory.CreateDirectory(to);
                foreach (string save in SaveFiles)
                {
                    // The save decides: if the new folder has its own, none of the old one's files replace or join it.
                    if (File.Exists(Path.Combine(to, save))) continue;
                    foreach (string file in Directory.GetFiles(from, save + "*"))
                    {
                        string target = Path.Combine(to, Path.GetFileName(file));
                        if (File.Exists(target)) continue;
                        File.Copy(file, target);
                        copied++;
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[SaveMigration] Could not carry saves over from {from}: {e.Message}");
            }
            return copied;
        }
    }
}
