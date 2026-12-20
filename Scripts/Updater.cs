using Godot;
using System.Text.Json;

namespace TNBCY
{
    // In-game updater (C# only).
    //  * New content (routes, trains, numbers): downloads content.pck and loads it, no new APK needed.
    //  * New app version (C# code changes): shows a message and opens the APK download link.
    //  * v5.106: the HD models (assets.pck) are an on-demand download.
    //  * v5.107: every extra download (HD models and any later pack) is listed on the DOWNLOADS screen of the home menu, see PackStore.cs; this class only passes version.json on to it.
    public partial class Updater : Node
    {
        public const int ApkVersion = 221;   // v5.177: the background-track and sleeper-reuse features take over their pieces before the first build tick (no double build at the start)   // keep equal to version/code in the Android export preset
        const int ContentScale = 100;      // content version = app version * 100 + patch number (content_patch.txt)
        static int BuiltInContent { get { return ApkVersion * ContentScale; } }
        const string CfgPath = "user://update.cfg", PackFile = "content.pck", PackPath = "user://content.pck";

        public class Remote
        {
            public int apkVersion; public int contentVersion; public string apkUrl = ""; public string pckUrl = ""; public string notes = "";
            public int assetsVersion; public int assetsApk; public long assetsBytes; public string assetsUrl = "";   // HD models pack (v5.106)
            public System.Collections.Generic.List<RemotePack> packs = new System.Collections.Generic.List<RemotePack>();   // extra packs (v5.107)
        }
        public class Config { public string versionUrl = ""; }

        public System.Action<string> Message;               // short toast messages
        public System.Action<string> Status;                // one line shown in the menu: what the update check found
        public System.Action<string, string> ApkAvailable;  // notes, url
        HttpRequest http; Remote remote;
        string versionUrl = ""; int tries;

        // Call before loading any game data so downloaded content overrides the built-in files.
        public static void LoadSavedPack()
        {
            AssetPack.LoadSaved();     // HD models downloaded earlier
            PackStore.LoadAll();       // extra packs downloaded earlier (v5.107)
            if (!Godot.FileAccess.FileExists(PackPath)) return;
            if (SavedVersion() < BuiltInContent)   // the installed app is newer than the downloaded pack: the app's own data wins, drop the old pack
            {
                using (var d = DirAccess.Open("user://")) { if (d != null) d.Remove(PackFile); }
                return;
            }
            ProjectSettings.LoadResourcePack(PackPath);
        }
        static int SavedVersion()
        {
            var cf = new ConfigFile();
            return cf.Load(CfgPath) == Error.Ok ? cf.GetValue("content", "version", 0).AsInt32() : 0;
        }
        static int LocalVersion() { return System.Math.Max(SavedVersion(), BuiltInContent); }   // what is built into the app counts as already installed
        static void SaveVersion(int v)
        {
            var cf = new ConfigFile(); cf.Load(CfgPath); cf.SetValue("content", "version", v); cf.Save(CfgPath);
        }

        public override void _Ready()
        {
            Config cfg;
            try
            {
                using var f = Godot.FileAccess.Open("res://Data/update_config.json", Godot.FileAccess.ModeFlags.Read);
                cfg = JsonSerializer.Deserialize<Config>(f.GetAsText(), new JsonSerializerOptions { IncludeFields = true });
            }
            catch { Status?.Invoke("Update check: settings file not found"); return; }
            if (cfg == null || string.IsNullOrWhiteSpace(cfg.versionUrl)) { Status?.Invoke("Update check: off (no address set)"); return; }   // updates switched off until a URL is set

            Status?.Invoke("Update check: checking...");
            versionUrl = cfg.versionUrl; tries = 0;
            http = new HttpRequest { Timeout = 30 }; AddChild(http);     // v5.107: 30 seconds (was 15) and up to 3 tries
            http.RequestCompleted += OnVersion;
            var err = http.Request(versionUrl);
            if (err != Error.Ok) Status?.Invoke("Update check: could not start (" + err + ")");
        }

        void OnVersion(long result, long code, string[] headers, byte[] body)
        {
            if ((result != 0 || code != 200) && tries < 2)
            {
                tries++;
                Status?.Invoke("Update check: trying again (" + (tries + 1) + "/3)...");
                if (http.Request(versionUrl) == Error.Ok) return;
            }
            http.RequestCompleted -= OnVersion;
            if (result != 0) { Status?.Invoke("Update check: no connection (error " + result + ")"); return; }   // offline: just keep playing
            if (code != 200) { Status?.Invoke("Update check: server answered " + code); return; }
            try { remote = JsonSerializer.Deserialize<Remote>(System.Text.Encoding.UTF8.GetString(body), new JsonSerializerOptions { IncludeFields = true }); }
            catch { Status?.Invoke("Update check: answer not readable"); return; }
            if (remote == null) { Status?.Invoke("Update check: answer empty"); return; }
            Status?.Invoke("Update check: this is build " + ApkVersion + ", newest is " + remote.apkVersion + (remote.apkVersion > ApkVersion ? " - update available" : " - up to date"));

            PackStore.SetRemote(remote);     // v5.107: the packs on the DOWNLOADS screen (HD models and any extra pack)
            if (remote.apkVersion > ApkVersion && !string.IsNullOrEmpty(remote.apkUrl)) { ApkAvailable?.Invoke(remote.notes, remote.apkUrl); return; }
            if (remote.contentVersion > LocalVersion() && !string.IsNullOrEmpty(remote.pckUrl))
            {
                Message?.Invoke("Downloading update...");
                http.Timeout = 0; http.DownloadFile = PackPath + ".tmp";
                http.RequestCompleted += OnPack; http.Request(remote.pckUrl);
            }
        }

        void OnPack(long result, long code, string[] headers, byte[] body)
        {
            http.RequestCompleted -= OnPack;
            if (result != 0 || code != 200) { Message?.Invoke("Update download failed"); return; }
            using (var d = DirAccess.Open("user://"))
            {
                if (d == null) { Message?.Invoke("Update download failed"); return; }   // storage folder could not be opened
                if (d.FileExists(PackFile)) d.Remove(PackFile);
                d.Rename(PackFile + ".tmp", PackFile);
            }
            SaveVersion(remote.contentVersion);
            ProjectSettings.LoadResourcePack(PackPath);
            Message?.Invoke("Update installed");
            GetTree().ReloadCurrentScene();
        }
    }
}
