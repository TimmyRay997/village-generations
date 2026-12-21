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

#if VG_NEXT
        // Write the ordinary archive to a verified staging file first. If the
        // process exits during primary commit, the intact file can serve as a
        // recovery copy. These files are never imported across save revisions.
        private static string SnapshotDigest(string text)
        {
            using (var sha=SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(text))).Replace("-","");
        }

        private static string RevisionKey(string archive) => SnapshotDigest(
            Path.GetFileName(Path.GetDirectoryName(archive)) + "/" + Path.GetFileName(archive));

        private string StageFamily(string savePath,string local,string json,out string archive)
        {
            archive=null;
            string staging=null;
            try
            {
                archive=ArchivePath(savePath,local);
                string folder=Path.Combine(archiveRoot,"Staging");
                Directory.CreateDirectory(folder);
                string name=RevisionKey(archive)+"."+SnapshotDigest(json)+"."+Guid.NewGuid().ToString("N").Substring(0,12)+".txn";
                staging=Path.Combine(folder,name);
                File.WriteAllText(staging,json);
                return staging;
            }
            catch(Exception e)
            {
                DiscardStage(staging);
                Logger.LogWarning("Cannot stage a family backup; trying normal save: "+e.Message);
                return null;
            }
        }

        private void DiscardStage(string staging)
        {
            if(staging==null) return;
            try { if(File.Exists(staging)) File.Delete(staging); }
            catch(Exception e) { Logger.LogWarning("Family staging cleanup skipped: "+e.Message); }
        }

        private void PublishStage(string staging,string archive,string savePath)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(archive));
                if(File.Exists(archive)) return;
                File.Move(staging,archive);
                Logger.LogInfo("Family backup created for "+Path.GetFileName(savePath));
            }
            catch(Exception e) { Logger.LogWarning("Family backup skipped: "+e.Message); }
        }

        private string InterruptedFamily(string savePath,string local,string pending)
        {
            string folder=Path.Combine(archiveRoot,"Staging");
            if(!Directory.Exists(folder) || !File.Exists(savePath)) return pending;
            // Avoid hashing an entire save on top of the ordinary load path
            // when the previous session left no transactions behind.
            if(Directory.GetFiles(folder,"*.txn").Length==0) return pending;
            string archive=ArchivePath(savePath,local);
            string prefix=RevisionKey(archive)+".";
            DateTime last=File.Exists(local)?File.GetLastWriteTimeUtc(local):DateTime.MinValue;
            if(pending!=null && File.GetLastWriteTimeUtc(pending)>last) last=File.GetLastWriteTimeUtc(pending);
            string recovered=null, digest=null;
            bool incomplete=false;
            foreach(var path in Directory.GetFiles(folder,prefix+"*.txn"))
            {
                if(File.GetLastWriteTimeUtc(path)<=last) continue;
                string[] parts=Path.GetFileName(path).Split('.');
                if(parts.Length!=4 || parts[1].Length!=64 || parts[2].Length!=12) continue;
                string json=File.ReadAllText(path);
                if(SnapshotDigest(json)!=parts[1]) { incomplete=true; continue; }
                ParseFamily(json);
                if(digest!=null && digest!=parts[1])
                    throw new InvalidDataException("Conflicting interrupted family writes. Keep both backups and inspect this save.");
                recovered=path;
                digest=parts[1];
            }
            if(recovered!=null) return recovered;
            if(incomplete && pending==null)
            {
                if(File.Exists(archive)) return archive;
                throw new InvalidDataException("Incomplete family write. Load a matching backup before continuing.");
            }
            return pending;
        }
#endif

        // A locked JSON must not roll a newly saved settlement back to an old
        // family. Pending snapshots are separate, immutable and revision-specific.
        private string PendingPath(string savePath, string local)
        {
            string key=Path.GetFileNameWithoutExtension(local);
            string archive=ArchivePath(savePath,local);
            return Path.Combine(archiveRoot,key,"Pending",Path.GetFileName(archive));
        }

        private string PendingFamily(string savePath,string local)
        {
#if VG_NEXT
            return InterruptedFamily(savePath,local,CommittedPendingFamily(savePath,local));
        }

        private string CommittedPendingFamily(string savePath,string local)
        {
#endif
            string folder=Path.Combine(archiveRoot,Path.GetFileNameWithoutExtension(local),"Pending");
            if(!Directory.Exists(folder) || !File.Exists(savePath)) return null;
            string pending=PendingPath(savePath,local);
            if(!File.Exists(pending)) return null;
            // Keep a deliberate later local repair. Do not write to either file on load.
            if(File.Exists(local) && File.GetLastWriteTimeUtc(local)>File.GetLastWriteTimeUtc(pending)) return null;
            return pending;
        }

        private bool TryPreserveSnapshot(string savePath,string local,string json)
        {
            try
            {
                string pending=PendingPath(savePath,local);
                if(!PublishMissing(pending,json) && File.ReadAllText(pending)!=json) return false;
                Logger.LogWarning("Family file unavailable. Saved a separate recovery snapshot for " +
                    Path.GetFileName(savePath) + ". It will be read only with this exact game save.");
                return true;
            }
            catch(Exception e)
            {
                Logger.LogWarning("Recovery snapshot unavailable: "+e.Message);
                return false;
            }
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
