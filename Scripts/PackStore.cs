using Godot;
using System.Collections.Generic;
using System.Text.Json;

namespace TNBCY
{
    // v5.107: every extra download of the game (HD models, graphics, sounds, routes, anything later) is a "pack": a .pck file the player downloads
    // from the DOWNLOADS screen. The list comes from version.json (the field "packs", filled by the build from extra_packs.json).
    // The HD models pack of v5.106 is shown as the first pack and still uses its own files, so it stays installed.
    // A pack is mounted at start (LoadAll) and right after it is installed. All code runs inside try/catch.
    public class RemotePack
    {
        public string id = "", title = "", desc = "", url = "";
        public int version = 1, minApk;
        public long bytes;
    }

    public class PackItem
    {
        public string id = "", title = "", desc = "", url = "";
        public int version, minApk, installed;
        public long bytes;
    }

    public static class PackStore
    {
        public const string HdId = "hd_models";
        const string Cfg = "user://packs.cfg";

        class Dl { public HttpRequest http; public PackItem item; public bool cancelled; }

        static Updater.Remote remote;
        static Node host;
        static bool refreshing;
        static string status = "";
        static readonly Dictionary<string, Dl> active = new Dictionary<string, Dl>();
        static readonly Dictionary<string, string> failed = new Dictionary<string, string>();

        public static System.Action Changed;
        public static bool HasRemote { get { return remote != null; } }
        public static bool Refreshing { get { return refreshing; } }
        public static string Status { get { return status; } }

        static void Fire()
        {
            var h = Changed; if (h == null) return;
            foreach (System.Delegate d in h.GetInvocationList())
            {
                try { ((System.Action)d)(); }
                catch (System.Exception ex) { GD.PrintErr("packs: " + ex.Message); }
            }
        }

        public static void SetRemote(Updater.Remote r)
        {
            remote = r; status = ""; Fire();
        }

        // ------------------------------------------------------------------ files
        static string Safe(string id)
        {
            var sb = new System.Text.StringBuilder();
            foreach (char c in (id ?? "").ToLowerInvariant())
                if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_' || c == '-') sb.Append(c);
            return sb.ToString();
        }

        static string PackName(string id) { return "pack_" + Safe(id) + ".pck"; }
        static string PackPath(string id) { return "user://" + PackName(id); }
        static string PartPath(string id) { return PackPath(id) + ".part"; }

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

        static void CleanPart(PackItem it)
        {
            if (it.id == AssetPackId) AssetPack.DeletePart(); else RemoveUser(PackName(it.id) + ".part");
        }
        const string AssetPackId = HdId;

        // ------------------------------------------------------------------ what is installed
        public static int Installed(string id)
        {
            try
            {
                if (id == HdId) return AssetPack.InstalledVersion();
                if (!Godot.FileAccess.FileExists(PackPath(id))) return 0;
                var cf = new ConfigFile(); if (cf.Load(Cfg) != Error.Ok) return 0;
                return cf.GetValue(id, "version", 0).AsInt32();
            }
            catch (System.Exception) { return 0; }
        }

        // Called at start (before the game data is loaded): mounts every pack that was downloaded earlier.
        public static void LoadAll()
        {
            try
            {
                var cf = new ConfigFile(); if (cf.Load(Cfg) != Error.Ok) return;
                foreach (string s in cf.GetSections())
                {
                    if (s == HdId) continue;
                    string p = PackPath(s);
                    if (Godot.FileAccess.FileExists(p) && !ProjectSettings.LoadResourcePack(p)) GD.PrintErr("pack " + s + " could not be opened");
                }
            }
            catch (System.Exception ex) { GD.PrintErr("packs: " + ex.Message); }
        }

        // the packs to show: what the server offers, plus what is installed on this phone (also when the phone is offline)
        public static List<PackItem> Items()
        {
            var list = new List<PackItem>(); var seen = new HashSet<string>();
            try
            {
                if (remote != null)
                {
                    if (!string.IsNullOrEmpty(remote.assetsUrl) && remote.assetsVersion > 0)
                    {
                        list.Add(new PackItem { id = HdId, title = "HD Models", desc = "Detailed 3D locomotives and coaches. Until they are installed, trains use simple models.", url = remote.assetsUrl, version = remote.assetsVersion, minApk = remote.assetsApk, bytes = remote.assetsBytes });
                        seen.Add(HdId);
                    }
                    if (remote.packs != null)
                        foreach (var p in remote.packs)
                        {
                            if (p == null) continue;
                            string id = Safe(p.id);
                            if (id.Length == 0 || string.IsNullOrEmpty(p.url) || !seen.Add(id)) continue;
                            list.Add(new PackItem { id = id, title = string.IsNullOrEmpty(p.title) ? p.id : p.title, desc = p.desc ?? "", url = p.url, version = p.version, minApk = p.minApk, bytes = p.bytes });
                        }
                }
                if (!seen.Contains(HdId) && AssetPack.InstalledVersion() > 0)
                {
                    list.Add(new PackItem { id = HdId, title = "HD Models", desc = "Detailed 3D locomotives and coaches.", version = AssetPack.InstalledVersion() });
                    seen.Add(HdId);
                }
                var cf = new ConfigFile();
                if (cf.Load(Cfg) == Error.Ok)
                    foreach (string s in cf.GetSections())
                    {
                        if (seen.Contains(s) || Installed(s) <= 0) continue;
                        list.Add(new PackItem { id = s, title = cf.GetValue(s, "title", s).AsString(), desc = cf.GetValue(s, "desc", "").AsString(), version = Installed(s) });
                        seen.Add(s);
                    }
            }
            catch (System.Exception ex) { GD.PrintErr("packs: " + ex.Message); }
            foreach (var it in list) it.installed = Installed(it.id);
            return list;
        }

        // busy / installed / needapp / update / get
        public static string State(PackItem it)
        {
            if (active.ContainsKey(it.id)) return "busy";
            if (string.IsNullOrEmpty(it.url)) return it.installed > 0 ? "installed" : "needapp";
            if (it.minApk > Updater.ApkVersion) return "needapp";
            if (it.installed <= 0) return "get";
            return it.installed < it.version ? "update" : "installed";
        }

        public static string LastError(string id) { string e; return failed.TryGetValue(id, out e) ? e : ""; }

        // ------------------------------------------------------------------ look for new packs
        static string ConfigUrl()
        {
            try
            {
                using var f = Godot.FileAccess.Open("res://Data/update_config.json", Godot.FileAccess.ModeFlags.Read);
                var cfg = JsonSerializer.Deserialize<Updater.Config>(f.GetAsText(), new JsonSerializerOptions { IncludeFields = true });
                return cfg != null && cfg.versionUrl != null ? cfg.versionUrl.Trim() : "";
            }
            catch (System.Exception) { return ""; }
        }

        static Node EnsureHost(Node from)
        {
            try
            {
                if (host != null && GodotObject.IsInstanceValid(host) && host.IsInsideTree()) return host;
                if (from == null || !from.IsInsideTree()) return null;
                host = new Node { Name = "PackHost" };
                from.GetTree().Root.AddChild(host);
                return host.IsInsideTree() ? host : null;
            }
            catch (System.Exception) { return null; }
        }

        // asks the server again (30 seconds, 3 tries)
        public static void Refresh(Node from)
        {
            if (refreshing) return;
            string url = ConfigUrl();
            if (url.Length == 0) { status = "Update check is off (no address set)."; Fire(); return; }
            Node h = EnsureHost(from);
            if (h == null) { status = "Not ready yet. Tap REFRESH again."; Fire(); return; }
            refreshing = true; status = "Checking for downloads..."; Fire();
            Attempt(h, url, 1);
        }

        static void Attempt(Node h, string url, int attempt)
        {
            var http = new HttpRequest { Timeout = 30 };
            h.AddChild(http);
            http.RequestCompleted += (long result, long code, string[] headers, byte[] body) =>
            {
                http.QueueFree();
                if (result == 0 && code == 200)
                {
                    try
                    {
                        var r = JsonSerializer.Deserialize<Updater.Remote>(System.Text.Encoding.UTF8.GetString(body), new JsonSerializerOptions { IncludeFields = true });
                        if (r != null) { refreshing = false; remote = r; status = ""; Fire(); return; }
                    }
                    catch (System.Exception) { }
                }
                if (attempt < 3) { status = "Checking again (" + (attempt + 1) + "/3)..."; Fire(); Attempt(h, url, attempt + 1); return; }
                refreshing = false;
                status = result != 0 ? "No connection (" + Why(result) + "). Tap REFRESH to try again." : "The server answered " + code + ". Tap REFRESH to try again.";
                Fire();
            };
            Error e = http.Request(url);
            if (e != Error.Ok) { http.QueueFree(); refreshing = false; status = "Could not start (" + e + "). Tap REFRESH."; Fire(); }
        }

        // ------------------------------------------------------------------ download
        // returns "" when the download started, otherwise a short reason
        public static string Start(Node from, PackItem it)
        {
            if (it == null) return "no pack";
            if (active.ContainsKey(it.id)) return "";
            if (string.IsNullOrEmpty(it.url)) return "no address";
            Node h = EnsureHost(from);
            if (h == null) return "not ready, try again";
            CleanPart(it);
            string part = it.id == HdId ? AssetPack.PartPath : PartPath(it.id);
            var http = new HttpRequest { Timeout = 0, UseThreads = true, DownloadFile = part, DownloadChunkSize = 262144 };
            h.AddChild(http);
            var dl = new Dl { http = http, item = it };
            http.RequestCompleted += (long result, long code, string[] headers, byte[] body) => OnDone(dl, result, code);
            Error e = http.Request(it.url);
            if (e != Error.Ok) { http.QueueFree(); return "could not start (" + e + ")"; }
            failed.Remove(it.id);
            active[it.id] = dl; Fire();
            return "";
        }

        public static void Cancel(string id)
        {
            Dl dl; if (!active.TryGetValue(id, out dl)) return;
            dl.cancelled = true;
            try { if (dl.http != null && GodotObject.IsInstanceValid(dl.http)) { dl.http.CancelRequest(); dl.http.QueueFree(); } } catch (System.Exception) { }
            dl.http = null; active.Remove(id); CleanPart(dl.item); Fire();
        }

        public static bool Progress(string id, out double got, out double total)
        {
            got = 0; total = 0; Dl dl;
            if (!active.TryGetValue(id, out dl) || dl.http == null || !GodotObject.IsInstanceValid(dl.http)) return false;
            got = dl.http.GetDownloadedBytes();
            double body = dl.http.GetBodySize();
            total = dl.item.bytes > 0 ? dl.item.bytes : (body > 0 ? body : 0);
            return true;
        }

        static void OnDone(Dl dl, long result, long code)
        {
            if (dl.cancelled) return;
            try { if (dl.http != null && GodotObject.IsInstanceValid(dl.http)) dl.http.QueueFree(); } catch (System.Exception) { }
            dl.http = null;
            string bad;
            if (result != 0) bad = Why(result);
            else if (code != 200) bad = "server answered " + code;
            else
            {
                try { bad = Install(dl.item); }
                catch (System.Exception ex) { bad = ex.Message; }
            }
            active.Remove(dl.item.id);
            if (bad.Length > 0) { failed[dl.item.id] = bad; CleanPart(dl.item); } else failed.Remove(dl.item.id);
            Fire();
        }

        // checks the finished file, moves it into place, mounts it and remembers its version
        static string Install(PackItem it)
        {
            if (it.id == HdId) return AssetPack.InstallPart(it.version, it.bytes);
            string part = PartPath(it.id), pack = PackPath(it.id), name = PackName(it.id);
            long len = FileLength(part);
            if (len <= 0) return "nothing was saved";
            if (it.bytes > 0 && len != it.bytes) return "the file is incomplete";
            using (var d = DirAccess.Open("user://"))
            {
                if (d == null) return "storage is not available";
                if (d.FileExists(name)) d.Remove(name);
                if (d.Rename(name + ".part", name) != Error.Ok) return "the file could not be saved";
            }
            if (!ProjectSettings.LoadResourcePack(pack)) { RemoveUser(name); return "the downloaded file could not be opened"; }
            var cf = new ConfigFile(); cf.Load(Cfg);
            cf.SetValue(it.id, "version", it.version); cf.SetValue(it.id, "title", it.title); cf.SetValue(it.id, "desc", it.desc);
            cf.Save(Cfg);
            return "";
        }

        static string Why(long r)
        {
            if (r >= 2 && r <= 6) return "no connection";
            if (r == 10 || r == 11) return "not enough storage space";
            if (r == 13) return "timed out";
            return "error " + r;
        }
    }
}
