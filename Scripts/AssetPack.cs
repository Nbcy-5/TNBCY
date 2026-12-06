using Godot;

namespace TNBCY
{
    // v5.106: the HD models (the .glb engines and coaches in Assets/Locos and Assets/Coaches, about 100 MB) are not inside the APK any more.
    // They live in assets.pck, a resource pack the player downloads from inside the game (button in the top-right corner of the menu,
    // see AssetPackManager.cs). Until it is installed every train is drawn with the built-in simple models, so the game always runs.
    //  * LoadSaved() mounts a pack that was downloaded earlier. Main calls it (through Updater.LoadSavedPack) before any model is loaded.
    //  * InstallPart() checks a finished download, moves it into place, mounts it and remembers its version.
    public static class AssetPack
    {
        public const string PackFile = "assets.pck", PartFile = "assets.pck.part";
        public const string PackPath = "user://assets.pck", PartPath = "user://assets.pck.part", CfgPath = "user://update.cfg";

        static bool mounted;

        public static int SavedVersion()
        {
            try
            {
                var cf = new ConfigFile();
                return cf.Load(CfgPath) == Error.Ok ? cf.GetValue("assets", "version", 0).AsInt32() : 0;
            }
            catch (System.Exception) { return 0; }
        }

        static void SaveVersion(int v)
        {
            var cf = new ConfigFile(); cf.Load(CfgPath); cf.SetValue("assets", "version", v); cf.Save(CfgPath);
        }

        // the version of the pack on this phone, 0 when there is none
        public static int InstalledVersion()
        {
            return Godot.FileAccess.FileExists(PackPath) ? SavedVersion() : 0;
        }

        public static void LoadSaved()
        {
            try
            {
                if (mounted || InstalledVersion() <= 0) return;
                mounted = ProjectSettings.LoadResourcePack(PackPath);
                if (!mounted) GD.PrintErr("assets.pck could not be opened");
            }
            catch (System.Exception ex) { GD.PrintErr("assets.pck: " + ex.Message); }
        }

        static long FileLength(string path)
        {
            try
            {
                using (var f = Godot.FileAccess.Open(path, Godot.FileAccess.ModeFlags.Read))
                {
                    if (f == null) return 0;
                    return (long)f.GetLength();
                }
            }
            catch (System.Exception) { return 0; }
        }

        static void RemoveUser(string name)
        {
            try
            {
                using (var d = DirAccess.Open("user://"))
                {
                    if (d != null && d.FileExists(name)) d.Remove(name);
                }
            }
            catch (System.Exception) { }
        }

        public static void DeletePart() { RemoveUser(PartFile); }

        // Called when the download has finished. Returns "" when the pack is installed and in use, otherwise a short reason.
        public static string InstallPart(int version, long expectedBytes)
        {
            long len = FileLength(PartPath);
            if (len <= 0) return "nothing was saved";
            if (expectedBytes > 0 && len != expectedBytes) { DeletePart(); return "the file is incomplete"; }
            using (var d = DirAccess.Open("user://"))
            {
                if (d == null) return "storage is not available";
                try
                {
                    if (d.FileExists(PackFile)) d.Remove(PackFile);
                    if (d.Rename(PartFile, PackFile) != Error.Ok) return "the file could not be saved";
                }
                catch (System.Exception ex) { return ex.Message; }
            }
            if (!ProjectSettings.LoadResourcePack(PackPath))
            {
                RemoveUser(PackFile); SaveVersion(0);
                return "the downloaded file could not be opened";
            }
            mounted = true;
            SaveVersion(version);
            return "";
        }
    }
}
