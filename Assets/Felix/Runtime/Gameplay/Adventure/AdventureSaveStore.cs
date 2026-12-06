#nullable enable

using System;
using System.IO;
using System.Text;
using Felix.Core.Adventure;
using UnityEngine;

namespace Felix.Runtime.Adventure
{
    public enum TrialSaveStatus { Ready, Missing, Backup, Corrupt, Unsupported, Unavailable }

    public sealed class AdventureSaveStore
    {
        private readonly string path;
        private readonly string beaconPath;
        private readonly string openingPath;
        private readonly TrialRules rules;
        private readonly object gate = new();

        public AdventureSaveStore(string directory, TrialRules rules)
        {
            path = Path.Combine(directory, "save.json");
            beaconPath = Path.Combine(directory, "beacon.json");
            openingPath = Path.Combine(directory, "opening-progress.txt");
            this.rules = rules;
        }

        public DateTime? LastWriteUtc { get; private set; }

        internal int ReadOpeningProgress()
        {
            lock (gate)
            {
                try
                {
                    using var file = new FileStream(openingPath, FileMode.Open, FileAccess.Read, FileShare.Read);
                    int value = file.ReadByte() - '0';
                    return file.Length == 1 && value is >= 0 and <= 8 ? value : 0;
                }
                catch (IOException) { return 0; }
                catch (UnauthorizedAccessException) { return 0; }
            }
        }

        internal bool SaveOpeningProgress(int pages)
        {
            if (pages is < 0 or > 8) return false;
            lock (gate)
            {
                string temp = openingPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(openingPath)!);
                    using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        file.WriteByte((byte)('0' + pages));
                        file.Flush(true);
                    }
                    if (File.Exists(openingPath)) File.Replace(temp, openingPath, null);
                    else File.Move(temp, openingPath);
                    return true;
                }
                catch (IOException) { return false; }
                catch (UnauthorizedAccessException) { return false; }
                finally { RemoveTemporary(temp); }
            }
        }

        public TrialSaveStatus Load(out TrialCharacter? character)
        {
            lock (gate) return Inspect(out character, out _);
        }

        private TrialSaveStatus Inspect(out TrialCharacter? character, out string source)
        {
            var manual = ReadWithBackup(path, out character, out source);
            var beacon = ReadWithBackup(beaconPath, out var recovered, out string beaconSource);
            LastWriteUtc = null;
            if (manual == TrialSaveStatus.Unsupported || beacon == TrialSaveStatus.Unsupported ||
                manual == TrialSaveStatus.Unavailable || beacon == TrialSaveStatus.Unavailable)
            {
                character = null;
                return manual == TrialSaveStatus.Unsupported || beacon == TrialSaveStatus.Unsupported
                    ? TrialSaveStatus.Unsupported : TrialSaveStatus.Unavailable;
            }
            if (recovered != null && (character == null || WrittenAt(beaconSource) > WrittenAt(source)))
            {
                character = recovered;
                source = beaconSource;
            }
            if (character == null)
                return manual == TrialSaveStatus.Missing && beacon == TrialSaveStatus.Missing
                    ? TrialSaveStatus.Missing : TrialSaveStatus.Corrupt;
            LastWriteUtc = WrittenAt(source);
            return manual is TrialSaveStatus.Backup or TrialSaveStatus.Corrupt ||
                   beacon is TrialSaveStatus.Backup or TrialSaveStatus.Corrupt
                ? TrialSaveStatus.Backup : TrialSaveStatus.Ready;
        }

        private static DateTime WrittenAt(string file)
        {
            try { return File.GetLastWriteTimeUtc(file); }
            catch (IOException) { return DateTime.MinValue; }
            catch (UnauthorizedAccessException) { return DateTime.MinValue; }
        }

        private TrialSaveStatus ReadWithBackup(string target, out TrialCharacter? character, out string source)
        {
            source = target;
            var primary = Read(target, out character);
            if (primary is TrialSaveStatus.Unsupported or TrialSaveStatus.Unavailable) return primary;
            var backup = Read(target + ".bak", out var backupCharacter);
            if (backup is TrialSaveStatus.Unsupported or TrialSaveStatus.Unavailable) return backup;
            if (primary == TrialSaveStatus.Ready) return primary;
            if (backup == TrialSaveStatus.Ready)
            {
                character = backupCharacter;
                source = target + ".bak";
                return TrialSaveStatus.Backup;
            }
            return backup != TrialSaveStatus.Missing ? backup : primary;
        }

        public bool Save(TrialCharacter character, out string message) => Write(path, character, out message);

        internal bool SaveFirstTalent(TrialCharacter character, out string message)
        {
            lock (gate)
            {
                var status = Inspect(out var existing, out _);
                if (status != TrialSaveStatus.Ready || existing == null || existing.Id != character.Id ||
                    existing.Journal.Campaign.Awakened || !existing.Journal.Campaign.NeedsTalent)
                {
                    message = "m101.talent.saveConflict";
                    return false;
                }
                return Save(character, out message);
            }
        }

        public bool SaveBeacon(TrialCharacter character) =>
            character.Journal.BossDefeated && Write(beaconPath, character, out _);

        // Only the recovery confirmation in the menu calls this. Ordinary saves never repair files.
        public bool TryRecover()
        {
            lock (gate)
            {
                var status = Inspect(out _, out string newest);
                if (status != TrialSaveStatus.Backup) return status == TrialSaveStatus.Ready;
                try
                {
                    RepairBranch(path, newest);
                    RepairBranch(beaconPath, newest);
                    return Inspect(out _, out _) == TrialSaveStatus.Ready;
                }
                catch (IOException) { return false; }
                catch (UnauthorizedAccessException) { return false; }
            }
        }

        private void RepairBranch(string target, string newest)
        {
            var status = ReadWithBackup(target, out _, out string local);
            if (status is TrialSaveStatus.Missing or TrialSaveStatus.Ready) return;
            if (status is not (TrialSaveStatus.Backup or TrialSaveStatus.Corrupt))
                throw new IOException("Save changed before recovery.");
            string source = status == TrialSaveStatus.Backup ? local : newest;
            string label = ".recovery-" + Guid.NewGuid().ToString("N");
            string staged = target + label + ".tmp";
            try
            {
                File.Copy(source, staged);
                if (Read(staged, out _) != TrialSaveStatus.Ready) throw new IOException("Recovery copy failed validation.");
                // Keep permanent originals even after later manual saves rotate the regular .bak.
                if (File.Exists(target + ".bak")) File.Copy(target + ".bak", target + label + ".bak");
                if (File.Exists(target)) File.Replace(staged, target, target + label + ".original");
                else File.Move(staged, target);
            }
            finally { RemoveTemporary(staged); }
        }

        private bool Write(string target, TrialCharacter character, out string message)
        {
            lock (gate)
            {
                if (Inspect(out _, out _) is not (TrialSaveStatus.Missing or TrialSaveStatus.Ready))
                {
                    message = "The existing save needs recovery. Its files were kept.";
                    return false;
                }

                bool replacing = File.Exists(target);
                string temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    byte[] payload = Encoding.UTF8.GetBytes(JsonUtility.ToJson(character.Snapshot(), true));
                    using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        file.Write(payload, 0, payload.Length);
                        file.Flush(true);
                    }
                    if (Read(temp, out _) != TrialSaveStatus.Ready)
                    {
                        message = "Save validation failed.";
                        return false;
                    }
                    if (replacing) File.Replace(temp, target, target + ".bak");
                    else File.Move(temp, target);
                    LastWriteUtc = WrittenAt(target);
                    message = "Progress saved.";
                    return true;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    message = "Could not write the save. Check storage access and free space.";
                    return false;
                }
                finally
                {
                    RemoveTemporary(temp);
                }
            }
        }

        private static void RemoveTemporary(string temp)
        {
            try { File.Delete(temp); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private TrialSaveStatus Read(string file, out TrialCharacter? character)
        {
            character = null;
            try
            {
                using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (stream.Length > 1024 * 1024 || stream.Length == 0) return TrialSaveStatus.Corrupt;
                using var reader = new StreamReader(stream);
                var snapshot = JsonUtility.FromJson<TrialSaveData>(reader.ReadToEnd());
                if (snapshot != null && snapshot.schemaVersion > TrialSaveData.Version) return TrialSaveStatus.Unsupported;
                character = TrialCharacter.Restore(rules, snapshot);
                if (character!=null && snapshot!.schemaVersion>=2)
                {
                    if (!character.Journal.Matches(CampaignDefinition.Load().Quests) ||
                        snapshot.schemaVersion >= 6 && !ExpeditionDefinition.Load().Matches(character.Expedition))
                        character = null;
                }
                return character != null ? TrialSaveStatus.Ready : TrialSaveStatus.Corrupt;
            }
            catch (ArgumentException) { return TrialSaveStatus.Corrupt; }
            catch (FileNotFoundException) { return TrialSaveStatus.Missing; }
            catch (DirectoryNotFoundException) { return TrialSaveStatus.Missing; }
            catch (IOException) { return TrialSaveStatus.Unavailable; }
            catch (UnauthorizedAccessException) { return TrialSaveStatus.Unavailable; }
        }
    }
}
