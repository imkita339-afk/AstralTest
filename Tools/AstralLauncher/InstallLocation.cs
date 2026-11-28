using System;
using System.IO;

namespace AstralLauncher
{
    sealed class InstallLocation
    {
        public static readonly string DefaultFolder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AstralTest");

        readonly string preference;

        public InstallLocation(string preference)
        {
            this.preference = preference;
        }

        public static InstallLocation ForCurrentUser()
        {
            return new InstallLocation(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AstralLauncher", "installation.txt"));
        }

        public string Read()
        {
            try
            {
                if (File.Exists(preference))
                {
                    string folder = File.ReadAllText(preference).Trim();
                    if (Path.IsPathRooted(folder)) return Path.GetFullPath(folder);
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (ArgumentException) { }
            catch (NotSupportedException) { }
            return DefaultFolder;
        }

        public void Save(string folder)
        {
            string path = Path.GetFullPath(folder);
            Directory.CreateDirectory(Path.GetDirectoryName(preference));
            string temporary = preference + ".tmp";
            File.WriteAllText(temporary, path);
            if (File.Exists(preference)) File.Replace(temporary, preference, null);
            else File.Move(temporary, preference);
        }

        public static string FromSelectedFolder(string parent)
        {
            var folder = new DirectoryInfo(parent);
            if (string.Equals(folder.Name, "Astral", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(folder.FullName, DefaultFolder, StringComparison.OrdinalIgnoreCase)) return folder.FullName;
            return Path.Combine(folder.FullName, "Astral");
        }
    }
}
