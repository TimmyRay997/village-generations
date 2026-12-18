using System;
using System.IO;
using System.Security.Cryptography;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace VillageGenerations
{
    public sealed partial class Plugin
    {
        private string archiveRoot;

        private static SaveState ParseFamily(string json)
        {
            var data = JObject.Parse(json);
            if (!(data["FamilyLinks"] is JArray) && !(data["Pregnancies"] is JArray)
                && !(data["Relationships"] is JArray))
                throw new InvalidDataException("Unrecognized family data.");
            var state = data.ToObject<SaveState>();
            if (state.SchemaVersion < 1 || state.SchemaVersion > 2)
                throw new InvalidDataException("Unsupported family schema.");
            return state;
        }

        // Save names rotate. Never restore a snapshot from another revision of the same slot.
        private string ArchivePath(string savePath, string local)
        {
            using (var file = File.Open(savePath, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var sha = SHA256.Create())
            {
                if (file.Length == 0) throw new InvalidDataException("Empty game save.");
                string digest = BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "");
                return Path.Combine(archiveRoot, Path.GetFileNameWithoutExtension(local), digest + ".json");
            }
        }

        private static bool PublishMissing(string target, string json)
        {
            if (File.Exists(target)) return false;
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            string temp = Path.Combine(Path.GetDirectoryName(target), Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                File.WriteAllText(temp, json);
                File.Move(temp, target);
                return true;
            }
            catch (IOException) when (File.Exists(target)) { return false; }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        private void ArchiveFamily(string savePath, string local, string json)
        {
            try
            {
                if (PublishMissing(ArchivePath(savePath, local), json))
                    Logger.LogInfo("Family backup created for " + Path.GetFileName(savePath));
            }
            catch (Exception ex) { Logger.LogWarning("Family backup skipped: " + ex.Message); }
        }

        private void RestoreFamily(string savePath, string local)
        {
            if (File.Exists(local) || !File.Exists(savePath)) return;
            string source = ArchivePath(savePath, local);
            string origin = "shared backup";
            if (!File.Exists(source))
            {
                if (String.IsNullOrWhiteSpace(previousGameDirectory)) return;
                // Older builds have no save digest. Only trust an explicitly selected installation.
                if (Directory.Exists(Path.GetDirectoryName(source)))
                {
                    Logger.LogWarning("Different save revision. Skipping legacy family import.");
                    return;
                }
                string folder = Path.Combine(previousGameDirectory.Trim(), "BepInEx", "config", "VillageGenerations");
                if (!Directory.Exists(folder)) throw new DirectoryNotFoundException("Check PreviousGameDirectory.");
                source = Path.Combine(folder, Path.GetFileName(local));
                if (!File.Exists(source)) return;
                origin = "previous installation";
            }
            string json = File.ReadAllText(source);
            ParseFamily(json);
            if (PublishMissing(local, json))
                Logger.LogInfo("Family migrated from " + origin + " for " + Path.GetFileName(savePath));
        }
    }
}
