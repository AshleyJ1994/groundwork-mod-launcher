using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace GroundworkLauncher {
    public sealed class Mod {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Category { get; set; }
        public string MapTarget { get; set; }
        public string RuntimeRole { get; set; }
        public string[] Requires { get; set; }
        public string File { get; set; }
        public bool Enabled { get; set; }
        public long FileLength { get; set; }
        public long LastWriteUtcTicks { get; set; }
    }
    public sealed class Settings {
        public string Game { get; set; }
        public string MapRuntime { get; set; }
        public string Window { get; set; }
        public int Slot { get; set; }
        public bool Safe { get; set; }
        public List<Mod> Mods { get; set; }
        public List<Mod> PendingImports { get; set; }
        public Settings() {
            Game = @"C:\Program Files (x86)\Steam\steamapps\common\Groundwork Simulator";
            MapRuntime = ""; Window = "1280x800"; Slot = 10; Safe = true;
            Mods = new List<Mod>(); PendingImports = new List<Mod>();
        }
    }
    internal sealed class Store {
        public static readonly string[] Categories = {"Scripts / Tools", "Maps", "Vehicles",
            "Items", "Production Facilities", "Prefabs"};
        public static readonly string[] Sizes = {"1024x700", "1280x800", "1600x900", "1920x1080"};
        public readonly string Home;
        public readonly string Base;
        readonly string saves;
        public Store(string home = null, string application = null, string saveRoot = null) {
            Home = home ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GroundworkLauncher");
            Base = application ?? AppDomain.CurrentDomain.BaseDirectory;
            saves = saveRoot ?? Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        }
        public string Project { get { return Directory.GetParent(Base.TrimEnd(Path.DirectorySeparatorChar)).FullName; } }
        public string Builder { get { return Path.Combine(Base, "NativeLauncher", "dist", "Vehicle Runtime Builder.exe"); } }
        public readonly JavaScriptSerializer Json = new JavaScriptSerializer();
        string Config { get { return Path.Combine(Home, "launcher.json"); } }

        public Settings Load() {
            if (File.Exists(Config)) return Json.Deserialize<Settings>(File.ReadAllText(Config));
            var settings = new Settings();
            string old = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "GroundworkVehicleModLoader", "settings.json");
            if (File.Exists(old)) {
                var previous = Json.Deserialize<Dictionary<string, object>>(File.ReadAllText(old));
                settings.Game = Field(previous, "game", settings.Game);
                settings.Window = Field(previous, "window_size", settings.Window);
                object slot, safe, packages;
                if (previous.TryGetValue("slot", out slot) && slot is int) settings.Slot = (int)slot;
                if (previous.TryGetValue("safe_mode", out safe) && safe is bool) settings.Safe = (bool)safe;
                if (previous.TryGetValue("packages", out packages) && packages is System.Collections.IEnumerable) {
                    foreach (var item in (System.Collections.IEnumerable)packages) {
                        var record = item as Dictionary<string, object>;
                        if (record == null) continue;
                        string archive = Field(record, "archive", "");
                        if (File.Exists(archive)) settings.Mods.Add(new Mod {
                            Id = Field(record, "mod_id", ""), Name = Field(record, "name", ""), Category = "Vehicles",
                            File = archive, Enabled = !record.ContainsKey("enabled") || Equals(record["enabled"], true)
                        });
                    }
                }
            }
            string bundled = Path.Combine(Base, "Packages", "Volvo L120H.gwsvehicle");
            if (settings.Mods.Count == 0 && File.Exists(bundled)) settings.Mods.Add(new Mod {
                Id = "volvo-l120h", Name = "Volvo L120H", Category = "Vehicles", File = bundled, Enabled = true
            });
            return settings;
        }
        public void Save(Settings settings) {
            Directory.CreateDirectory(Home);
            string temp = Path.Combine(Home, Guid.NewGuid().ToString("N") + ".tmp");
            try {
                System.IO.File.WriteAllText(temp, Json.Serialize(settings), new UTF8Encoding(false));
                if (File.Exists(Config)) File.Replace(temp, Config, null);
                else File.Move(temp, Config);
            } finally { if (File.Exists(temp)) File.Delete(temp); }
        }
        string VehicleSavePath(int slot, List<Mod> packages) {
            bool tipper = packages.Any(mod => mod.RuntimeRole == "aggregate-tipper");
            bool loaders = packages.Any(mod => mod.Category == "Vehicles" && mod.RuntimeRole != "aggregate-tipper");
            string profile = tipper ? (loaders ? "groundwork-mix-test0" : "groundwork-tipper-v1") : "groundwork-mods-test";
            return Path.Combine(saves, profile, profile,
                "data", "saves", "slots", "slot-" + slot.ToString("00") + ".groundwork-simulator");
        }
        static Dictionary<string, string> VehicleSelection(IEnumerable<Mod> packages) {
            return packages.ToDictionary(Key, mod => mod.Name, StringComparer.Ordinal);
        }
        public bool CheckVehicleSave(int slot, List<Mod> packages) {
            string save = VehicleSavePath(slot, packages);
            if (!File.Exists(save)) return true;
            string receipt = save + ".launcher-mods.json";
            if (!File.Exists(receipt)) return false;
            var previous = Json.Deserialize<Dictionary<string, string>>(File.ReadAllText(receipt));
            if (previous == null || previous.Count == 0)
                throw new InvalidDataException("The slot's mod list could not be read.");
            var current = VehicleSelection(packages);
            var missing = previous.Where(entry => !current.ContainsKey(entry.Key)).Select(entry => entry.Value).ToArray();
            if (missing.Length > 0)
                throw new InvalidOperationException("Slot " + slot + " requires " + String.Join(", ", missing) +
                    ". Re-enable these mods or choose a different slot.");
            var added = current.Where(entry => !previous.ContainsKey(entry.Key)).Select(entry => entry.Value).ToArray();
            if (added.Length > 0)
                throw new InvalidOperationException("Slot " + slot + " was saved without " + String.Join(", ", added) +
                    ". Restore its mod selection or choose a different slot.");
            return true;
        }
        public void RecordVehicleSave(int slot, List<Mod> packages) {
            string save = VehicleSavePath(slot, packages);
            string receipt = save + ".launcher-mods.json";
            Directory.CreateDirectory(Path.GetDirectoryName(save));
            string temp = Path.Combine(Path.GetDirectoryName(save), Guid.NewGuid().ToString("N") + ".tmp");
            try {
                File.WriteAllText(temp, Json.Serialize(VehicleSelection(packages)), new UTF8Encoding(false));
                if (File.Exists(receipt)) File.Replace(temp, receipt, null);
                else File.Move(temp, receipt);
            } finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        public string ModsFolder(Settings settings) {
            return Path.Combine(Path.GetFullPath(settings.Game), "Mods");
        }
        public string EnsureModsFolder(Settings settings) {
            if (!File.Exists(Path.Combine(settings.Game, "game.exe")))
                throw new IOException("Choose the Groundwork game folder in Settings.");
            string folder = ModsFolder(settings);
            Directory.CreateDirectory(folder);
            if ((File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("The Mods folder must be inside the configured game folder.");
            return folder;
        }
        static bool GameMod(Mod mod) {
            return mod.Category == "Vehicles" || mod.Category == "Maps" || !String.IsNullOrEmpty(mod.MapTarget) ||
                mod.RuntimeRole == "aggregate-tipper-pto";
        }
        static bool SameFile(string left, string right) {
            return String.Equals(left, right, StringComparison.OrdinalIgnoreCase);
        }
        static string Key(Mod mod) {
            return mod.Category + ":" + mod.Id;
        }
        static void Stamp(Mod mod, FileInfo info) {
            mod.FileLength = info.Length;
            mod.LastWriteUtcTicks = info.LastWriteTimeUtc.Ticks;
        }
        static string AutoCategory(string path) {
            switch (Path.GetExtension(path).ToLowerInvariant()) {
                case ".gwsvehicle": case ".groundwork-simulator-map": case ".gwsmod": return "All mods";
                case ".exe": case ".cmd": case ".bat": case ".ps1": case ".dll": return "Scripts / Tools";
                default: return null;
            }
        }
        public List<string> RefreshLibrary(Settings settings, bool migrate) {
            string folder = EnsureModsFolder(settings);
            var issues = new List<string>();
            var previous = (settings.Mods ?? new List<Mod>()).Where(m => !String.IsNullOrEmpty(m.File)).ToList();
            var known = previous.GroupBy(m => m.File, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);
            var pending = new List<Mod>();
            var migrations = settings.PendingImports ?? new List<Mod>();
            if (migrate) migrations = migrations.Concat(previous.Where(
                m => !SameFile(Path.GetDirectoryName(m.File), folder))).ToList();
            foreach (var old in migrations.Where(m => File.Exists(m.File)).GroupBy(
                     m => m.File, StringComparer.OrdinalIgnoreCase).Select(group => group.First())) {
                try {
                    var installed = Import(old.File, old.Category, settings, old);
                    installed.Enabled = old.Enabled && GameMod(installed);
                    known[installed.File] = installed;
                } catch (Exception error) {
                    pending.Add(old);
                    issues.Add("Could not copy " + old.Name + ": " + error.Message);
                }
            }
            // The existing selection wins if a second file declares the same mod ID.
            var selected = new Dictionary<string, Mod>(StringComparer.OrdinalIgnoreCase);
            foreach (string path in Directory.GetFiles(folder).OrderByDescending(path => known.ContainsKey(path))
                     .ThenBy(path => path, StringComparer.OrdinalIgnoreCase)) {
                Mod old;
                known.TryGetValue(path, out old);
                string category = old == null ? AutoCategory(path) : old.Category;
                if (category == null) continue;
                try {
                    var info = new FileInfo(path);
                    if ((info.Attributes & FileAttributes.ReparsePoint) != 0)
                        throw new IOException("A link cannot be loaded as a mod.");
                    Mod mod = old != null && old.LastWriteUtcTicks == info.LastWriteTimeUtc.Ticks &&
                        old.FileLength == info.Length ? old : Inspect(path, category, old);
                    Stamp(mod, info);
                    mod.Enabled = old != null && old.Enabled && Key(old) == Key(mod) && GameMod(mod);
                    if (selected.ContainsKey(Key(mod))) {
                        issues.Add(Path.GetFileName(path) + ": duplicate ID " + mod.Id + ".");
                        continue;
                    }
                    selected.Add(Key(mod), mod);
                } catch (Exception error) {
                    issues.Add(Path.GetFileName(path) + ": " + error.Message);
                }
            }
            settings.Mods = selected.Values.ToList();
            settings.PendingImports = pending;
            return issues;
        }
        Mod Inspect(string source, string selectedCategory, Mod previous = null) {
            string extension = Path.GetExtension(source).ToLowerInvariant();
            string category = selectedCategory, name = Path.GetFileNameWithoutExtension(source), id = "", target = "", role = "";
            string[] required = new string[0];
            if (extension == ".gwsvehicle") {
                var output = CallBuilder("--project", Project, "--validate", source);
                var data = Json.Deserialize<Dictionary<string, object>>(output);
                category = "Vehicles"; name = Field(data, "name", ""); id = Field(data, "mod_id", "");
            } else if (extension == ".groundwork-simulator-map" || extension == ".gwsmod") {
                var manifest = Manifest(source);
                if (extension == ".groundwork-simulator-map") {
                    if (Field(manifest, "format", "") != "groundwork-simulator-map" || !VersionOne(manifest, "formatVersion"))
                        throw new InvalidDataException("This map needs the version 1 Groundwork map format.");
                    category = "Maps"; id = Field(manifest, "slug", "");
                    if (id == "main-map" || id == "main-map-v2")
                        throw new InvalidDataException("This map uses a stock campaign ID. Export it with a unique map slug.");
                } else {
                    if (Field(manifest, "format", "") != "groundwork-mod" || !VersionOne(manifest, "version"))
                        throw new InvalidDataException("This archive needs a version 1 Groundwork mod manifest.");
                    category = Field(manifest, "category", "");
                    id = Field(manifest, "mod_id", "");
                    role = Field(manifest, "runtime_role", "");
                    if (role.Length != 0) {
                        var checkedAddon = Json.Deserialize<Dictionary<string, object>>(CallBuilder("--project", Project, "--validate", source));
                        category = Field(checkedAddon, "category", "");
                        id = Field(checkedAddon, "mod_id", "");
                        role = Field(checkedAddon, "runtime_role", "");
                        required = ((System.Collections.IList)checkedAddon["requires"]).Cast<string>().ToArray();
                    } else {
                        if (!Categories.Contains(category) || category == "Maps" || category == "Vehicles")
                            throw new InvalidDataException("Choose a valid mod category and package format.");
                        target = MapPlacements.Target(manifest, category);
                    }
                }
                name = Field(manifest, "name", "");
            } else {
                if (category == "All mods") throw new InvalidDataException("Choose a category for this file first.");
                if (category == "Maps" || category == "Vehicles")
                    throw new InvalidDataException("Choose a Groundwork map or vehicle package.");
                if ((extension == ".exe" || extension == ".cmd" || extension == ".bat" ||
                     extension == ".ps1" || extension == ".dll") && category != "Scripts / Tools")
                    throw new InvalidDataException("Add programs and scripts under Scripts / Tools.");
                if (previous == null) {
                    id = Regex.Replace(name.ToLowerInvariant(), @"[^a-z0-9]+", "-").Trim('-');
                    if (id.Length > 48) id = id.Substring(0, 48).TrimEnd('-');
                } else {
                    id = previous.Id;
                    name = previous.Name;
                }
            }
            if (!Regex.IsMatch(id, @"^[a-z0-9][a-z0-9_-]{0,63}$") ||
                name.Length < 1 || name.Length > 120 || name.Any(Char.IsControl))
                throw new InvalidDataException("The mod needs a valid ID and display name.");
            return new Mod { Id = id, Name = name, File = source, Category = category, MapTarget = target,
                RuntimeRole = role, Requires = required };
        }
        public Mod Import(string source, string selectedCategory, Settings settings, Mod previous = null) {
            string folder = EnsureModsFolder(settings);
            source = Path.GetFullPath(source);
            var info = new FileInfo(source);
            if ((info.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("A link cannot be imported as a mod.");
            string hash = Hash(source);
            var mod = Inspect(source, selectedCategory, previous);
            string extension = Path.GetExtension(source).ToLowerInvariant();
            string destination = SameFile(Path.GetDirectoryName(source), folder) ? source :
                Path.Combine(folder, mod.Id + extension);
            if (File.Exists(destination) && !SameFile(destination, source)) {
                CheckPackageFile(destination);
                if (Hash(destination) != hash)
                    destination = Path.Combine(folder, mod.Id + "-" + hash.Substring(0, 16) + extension);
            }
            CheckPackageFile(destination);
            if (!File.Exists(destination)) {
                string temp = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try {
                    File.Copy(source, temp);
                    if (Hash(temp) != hash) throw new IOException("The original file changed during import.");
                    File.Move(temp, destination);
                } finally { if (File.Exists(temp)) File.Delete(temp); }
            } else if (Hash(destination) != hash) {
                throw new IOException("The library copy has changed.");
            }
            mod.File = destination;
            mod.Enabled = GameMod(mod);
            Stamp(mod, new FileInfo(destination));
            return mod;
        }
        static void CheckPackageFile(string path) {
            if (File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("A link cannot be used as an installed mod.");
        }
        static bool VersionOne(Dictionary<string, object> manifest, string key) {
            object v;
            return manifest.TryGetValue(key, out v) && v is int && (int)v == 1;
        }
        Dictionary<string, object> Manifest(string path) {
            using (var zip = ZipFile.OpenRead(path)) {
                var entry = zip.GetEntry("manifest.json");
                if (entry == null || entry.Length > 65536) throw new InvalidDataException("Missing or oversized package manifest.");
                using (var reader = new StreamReader(entry.Open())) {
                    char[] text = new char[65537];
                    int length = reader.ReadBlock(text, 0, text.Length);
                    if (length == text.Length) throw new InvalidDataException("Package manifest exceeds the size limit.");
                    return Json.Deserialize<Dictionary<string, object>>(new string(text, 0, length));
                }
            }
        }
        public static string Field(Dictionary<string, object> data, string field, string fallback) {
            object value;
            return data != null && data.TryGetValue(field, out value) && value is string ? (string)value : fallback;
        }
        public static string Hash(string path) {
            using (var file = File.OpenRead(path))
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "").ToLowerInvariant();
        }
        static string Quote(string part) {
            string escaped = Regex.Replace(part, @"(\\*)""", @"$1$1\""");
            return "\"" + Regex.Replace(escaped, @"(\\+)$", "$1$1") + "\"";
        }
        public string CallBuilder(params string[] args) {
            if (!File.Exists(Builder)) throw new FileNotFoundException("The bundled vehicle runtime builder is missing.", Builder);
            var info = new ProcessStartInfo(Builder, String.Join(" ", args.Select(Quote))) {
                CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true,
                RedirectStandardError = true, StandardErrorEncoding = Encoding.UTF8, StandardOutputEncoding = Encoding.UTF8
            };
            info.EnvironmentVariables["PYTHONIOENCODING"] = "utf-8";
            using (var process = Process.Start(info)) {
                var error = process.StandardError.ReadToEndAsync();
                var output = process.StandardOutput.ReadToEndAsync();
                process.WaitForExit();
                Task.WaitAll(error, output);
                if (process.ExitCode != 0)
                    throw new InvalidOperationException(error.Result.Trim().Length > 0 ? error.Result.Trim() : "Vehicle builder exited with an error.");
                return output.Result.Trim();
            }
        }
        public string PrepareVehicles(Settings settings, List<Mod> vehicles, string profile = null) {
            var args = new List<string> {"--project", Project, "--game", settings.Game,
                "--library", Path.Combine(Base, "Shared Runtimes")};
            if (profile != null) args.AddRange(new [] { "--profile", profile });
            args.Add("--");
            args.AddRange(vehicles.Select(mod => mod.File));
            string directory = CallBuilder(args.ToArray());
            string executable = Path.Combine(directory, "Groundwork Shared Vehicle Mods.exe");
            if (!File.Exists(executable)) throw new IOException("The prepared vehicle executable was not produced.");
            return executable;
        }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool CreateHardLink(string newFile, string existingFile, IntPtr unused);

        public string PrepareMaps(Settings settings, List<Mod> maps, List<Mod> placements = null) {
            placements = placements ?? new List<Mod>();
            if (String.IsNullOrWhiteSpace(settings.MapRuntime))
                throw new InvalidOperationException("Select a separate Groundwork 0.1.4.7 folder in Settings to use the legacy map menu.");
            string source = Path.GetFullPath(settings.MapRuntime);
            if (String.Equals(source.TrimEnd('\\'), Path.GetFullPath(settings.Game).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Choose your separate map-enabled game copy.");
            string exe = Path.Combine(source, "game.exe");
            if (!File.Exists(exe) || !File.Exists(Path.Combine(source, "assets", "assets.pak")))
                throw new IOException("The map game folder needs game.exe and assets\\assets.pak.");
            var spec = Json.Deserialize<Dictionary<string, object>>(File.ReadAllText(
                Path.Combine(Base, "NativeLauncher", "MapPatch", "menu-patch-data.json")));
            string originalHash = Field(spec, "original_sha256", "");
            string patchedHash = Field(spec, "patched_sha256", "");
            string executableHash = Hash(exe);
            if (executableHash != originalHash && executableHash != patchedHash)
                throw new InvalidOperationException("Maps require the supported Groundwork 0.1.4.7 copy or its Menu Map Selector build.");
            string workspace = Path.Combine(Home, "Map Sessions");
            Directory.CreateDirectory(workspace);
            string stage = Path.Combine(workspace, Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(stage);
            StageMapFiles(source, stage);
            string stagedExe = Path.Combine(stage, "game.exe");
            if (executableHash == patchedHash) File.Copy(exe, stagedExe);
            else PatchMapExecutable(exe, stagedExe, spec);
            IsolateMapProfile(stagedExe);
            string mapFolder = Path.Combine(stage, "assets", "maps");
            Directory.CreateDirectory(mapFolder);
            foreach (var mod in maps)
                File.Copy(mod.File, Path.Combine(mapFolder, mod.Id + ".groundwork-simulator-map"));
            if (placements.Count > 0) {
                string stockMap = Path.Combine(mapFolder, "main-map.groundwork-simulator-map");
                var targets = maps.ToDictionary(x => x.Id, x => x.File);
                targets.Add(MapPlacements.Slug(stockMap), stockMap);
                foreach (var group in placements.GroupBy(x => x.MapTarget)) {
                    string path;
                    if (!targets.TryGetValue(group.Key, out path))
                        throw new InvalidDataException("Enable the target map " + group.Key + " for " + group.First().Name + ".");
                    MapPlacements.Build(stockMap, path, group.ToList(), mapFolder);
                }
            }
            return stagedExe;
        }
        const string Steam0148 = "c16d7b048c2492c731de1aa2f9dfa5c05ec05dbfb58a4da1aab1987f1b050d7c";
        public string PrepareCurrentMap(Settings settings, Mod map, List<Mod> placements, List<Mod> vehicles = null) {
            string source = Path.GetFullPath(settings.Game);
            string exe = Path.Combine(source, "game.exe");
            string stock = Path.Combine(source, "assets", "maps", "main-map.groundwork-simulator-map");
            if (!File.Exists(exe) || !File.Exists(stock))
                throw new IOException("The Steam game folder needs game.exe and its stock map.");
            if (Hash(exe) != Steam0148)
                throw new InvalidOperationException("Map sessions require the supported Steam 0.1.4.8 executable.");
            string selected = map == null ? stock : map.File;
            string slug = MapPlacements.Slug(selected);
            var overlays = placements.Where(item => item.MapTarget == slug)
                .OrderBy(item => item.Category, StringComparer.Ordinal).ThenBy(item => item.Id, StringComparer.Ordinal).ToList();
            if (map == null && overlays.Count == 0)
                throw new InvalidOperationException("Enable a placement package for the stock map.");
            vehicles = vehicles ?? new List<Mod>();
            var fingerprints = overlays.Concat(vehicles.OrderBy(item => item.Id, StringComparer.Ordinal))
                .Select(item => item.Category + ":" + item.Id + ":" + Hash(item.File));
            string definition = String.Join("|", new[] { "steam-0148-map-v1", Hash(stock), Hash(selected) }.Concat(fingerprints));
            string profile;
            using (var sha = SHA256.Create()) {
                var identity = sha.ComputeHash(Encoding.UTF8.GetBytes(definition));
                profile = "gws-map-" + BitConverter.ToString(identity, 0, 6).Replace("-", "").ToLowerInvariant();
            }
            string workspace = Path.Combine(Home, "Map Sessions", "0.1.4.8");
            Directory.CreateDirectory(workspace);
            string final = Path.Combine(workspace, profile);
            string output = Path.Combine(final, "game.exe");
            if (File.Exists(output) && File.Exists(Path.Combine(final, "assets", "maps", Path.GetFileName(stock))))
                return output;
            string stage = Path.Combine(workspace, Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(stage);
            try {
                string stagedExe = Path.Combine(stage, "game.exe");
                if (vehicles.Count > 0) {
                    string custom = PrepareVehicles(settings, vehicles, profile);
                    StageMapFiles(Path.GetDirectoryName(custom), stage);
                    if (!CreateHardLink(stagedExe, custom, IntPtr.Zero)) File.Copy(custom, stagedExe);
                } else {
                    StageMapFiles(source, stage);
                    File.Copy(exe, stagedExe);
                    if (Hash(stagedExe) != Steam0148)
                        throw new InvalidDataException("Steam updated game.exe during staging. Try again when the update finishes.");
                    IsolateCurrentMapProfile(stagedExe, profile);
                }
                string mapFolder = Path.Combine(stage, "assets", "maps");
                string launchMap = Path.Combine(mapFolder, Path.GetFileName(stock));
                if (overlays.Count > 0) {
                    string variantFolder = Path.Combine(stage, "Placement Build");
                    Directory.CreateDirectory(variantFolder);
                    MapPlacements.Build(stock, selected, overlays, variantFolder);
                    selected = Directory.GetFiles(variantFolder, "*.groundwork-simulator-map").Single();
                }
                File.Copy(selected, launchMap, true);
                try { Directory.Move(stage, final); }
                catch (IOException) {
                    if (!File.Exists(output) || !File.Exists(Path.Combine(final, "assets", "maps", Path.GetFileName(stock)))) throw;
                }
                return output;
            } finally {
                if (Directory.Exists(stage)) Directory.Delete(stage, true);
            }
        }

        static void IsolateCurrentMapProfile(string executable, string name) {
            const int sectionSizeField = 592, sectionRva = 0x97f9000, sectionFile = 0x97f8200;
            const int virtualSize = 0x30b288a, stockNameRva = 0x9e8c4ae, codeOffset = 0xc00;
            byte[] profile = Encoding.ASCII.GetBytes(name);
            using (var stream = new FileStream(executable, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) {
                CheckBytes(stream, sectionSizeField, BitConverter.GetBytes(virtualSize));
                CheckBytes(stream, sectionFile + virtualSize, new byte[profile.Length]);
                foreach (int rva in new[] { 0x4daa2b5, 0x4daa2cc }) {
                    CheckBytes(stream, rva - codeOffset, Hex("488d15").Concat(
                        BitConverter.GetBytes(stockNameRva - rva - 7)).ToArray());
                }
                CheckBytes(stream, 0x93f5c21, Hex("ff25f1364000"));
                foreach (int rva in new[] { 0x4daa2b5, 0x4daa2cc })
                    WriteBytes(stream, rva - codeOffset + 3, BitConverter.GetBytes(sectionRva + virtualSize - rva - 7));
                WriteBytes(stream, 0x93f5c21, Hex("31c0c3909090"));
                WriteBytes(stream, sectionFile + virtualSize, profile);
                WriteBytes(stream, sectionSizeField, BitConverter.GetBytes(virtualSize + profile.Length));
            }
        }

        static void StageMapFiles(string source, string stage) {
            CopyFolder(Path.Combine(source, "assets"), Path.Combine(stage, "assets"), true);
            string shaders = Path.Combine(source, "shaders");
            if (Directory.Exists(shaders)) CopyFolder(shaders, Path.Combine(stage, "shaders"), false);
            foreach (string path in Directory.GetFiles(source)) {
                string extension = Path.GetExtension(path).ToLowerInvariant();
                if (extension == ".dll" || extension == ".ron" || extension == ".json" || extension == ".ini" ||
                    Path.GetFileName(path) == "steam_appid.txt")
                    File.Copy(path, Path.Combine(stage, Path.GetFileName(path)));
            }
        }

        static void IsolateMapProfile(string executable) {
            // The upstream 0.1.4.7 image has already passed the selector hash check.
            // Only the staged copy receives a separate save path and disables cloud writes.
            int sectionSizeField = 592;
            int rdataRva = 0x97e2000, rdataRaw = 0x97e0800, originalSize = 0x30abeda;
            byte[] profile = Encoding.ASCII.GetBytes("groundwork-map-mods0");
            using (var stream = new FileStream(executable, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) {
                CheckBytes(stream, sectionSizeField, BitConverter.GetBytes(originalSize));
                CheckBytes(stream, rdataRaw + originalSize, new byte[profile.Length]);
                foreach (int call in new[] { 0x4da8f15, 0x4da8f2c }) {
                    int callRva = call + 0xc00;
                    int originalRelative = 0x9e75246 - callRva - 7;
                    CheckBytes(stream, call, new byte[] {0x48, 0x8d, 0x15}.Concat(BitConverter.GetBytes(originalRelative)).ToArray());
                    WriteBytes(stream, call + 3, BitConverter.GetBytes(rdataRva + originalSize - callRva - 7));
                }
                CheckBytes(stream, 0x93de2e1, Hex("ff2531404000"));
                WriteBytes(stream, 0x93de2e1, Hex("31c0c3909090"));
                WriteBytes(stream, rdataRaw + originalSize, profile);
                WriteBytes(stream, sectionSizeField, BitConverter.GetBytes(originalSize + profile.Length));
            }
        }
        static void CheckBytes(Stream stream, long offset, byte[] expected) {
            stream.Position = offset;
            foreach (byte value in expected)
                if (stream.ReadByte() != value) throw new InvalidDataException("Unexpected bytes in the map save-profile adapter.");
        }
        static void WriteBytes(Stream stream, long offset, byte[] value) {
            stream.Position = offset;
            stream.Write(value, 0, value.Length);
        }
        static byte[] Hex(string value) {
            if (value.Length % 2 != 0) throw new InvalidDataException("Invalid map patch data.");
            var bytes = new byte[value.Length / 2];
            for (int i = 0; i < bytes.Length; i++) bytes[i] = Convert.ToByte(value.Substring(i * 2, 2), 16);
            return bytes;
        }
        void PatchMapExecutable(string source, string target, Dictionary<string, object> spec) {
            string dataFolder = Path.Combine(Base, "NativeLauncher", "MapPatch");
            string payloadPath = Path.Combine(dataFolder, "menu-payload.bin");
            if (Hash(payloadPath) != Field(spec, "payload_sha256", ""))
                throw new InvalidDataException("The bundled map selector payload failed verification.");
            byte[] original = File.ReadAllBytes(source), payload = File.ReadAllBytes(payloadPath);
            int split = (int)spec["payload_offset"], finalSize = (int)spec["patched_file_size"];
            if (original.Length != (int)spec["file_size"] || finalSize != original.Length + payload.Length ||
                split <= 0 || split > original.Length)
                throw new InvalidDataException("The map selector build does not match the game copy.");
            byte[] output = new byte[finalSize];
            Buffer.BlockCopy(original, 0, output, 0, split);
            foreach (var item in (System.Collections.IEnumerable)spec["patches"]) {
                var row = (Dictionary<string, object>)item;
                int offset = (int)row["offset"];
                byte[] before = Hex(Field(row, "original", "")), after = Hex(Field(row, "patched", ""));
                if (before.Length != after.Length || offset < 0 || offset > split - before.Length ||
                    !before.SequenceEqual(output.Skip(offset).Take(before.Length)))
                    throw new InvalidDataException("The map selector patch did not match the expected game bytes.");
                Buffer.BlockCopy(after, 0, output, offset, after.Length);
            }
            Buffer.BlockCopy(payload, 0, output, split, payload.Length);
            Buffer.BlockCopy(original, split, output, split + payload.Length, original.Length - split);
            using (var sha = SHA256.Create()) {
                string result = BitConverter.ToString(sha.ComputeHash(output)).Replace("-", "").ToLowerInvariant();
                if (result != Field(spec, "patched_sha256", ""))
                    throw new InvalidDataException("The staged map selector failed verification.");
            }
            File.WriteAllBytes(target, output);
        }
        static void CopyFolder(string source, string destination, bool omitMaps) {
            Directory.CreateDirectory(destination);
            foreach (string file in Directory.GetFiles(source)) {
                if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0) continue;
                string target = Path.Combine(destination, Path.GetFileName(file));
                if (Path.GetFileName(file) != "assets.pak" || !CreateHardLink(target, file, IntPtr.Zero))
                    File.Copy(file, target);
            }
            foreach (string folder in Directory.GetDirectories(source)) {
                if ((File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0) continue;
                if (omitMaps && String.Equals(Path.GetFileName(folder), "maps", StringComparison.OrdinalIgnoreCase)) {
                    string target = Path.Combine(destination, "maps");
                    Directory.CreateDirectory(target);
                    foreach (string map in Directory.GetFiles(folder))
                        if (Path.GetFileName(map).StartsWith("main-map.", StringComparison.OrdinalIgnoreCase) ||
                            Path.GetFileName(map).StartsWith("main-map-v2.", StringComparison.OrdinalIgnoreCase))
                            File.Copy(map, Path.Combine(target, Path.GetFileName(map)));
                } else CopyFolder(folder, Path.Combine(destination, Path.GetFileName(folder)), false);
            }
        }
    }


    internal sealed class Launcher : Form {
        static readonly Color Ink = Color.FromArgb(236, 237, 232), Fade = Color.FromArgb(166, 176, 166),
            BaseColor = Color.FromArgb(20, 25, 23), Sidebar = Color.FromArgb(27, 34, 30),
            PanelColor = Color.FromArgb(34, 42, 37), Line = Color.FromArgb(49, 62, 54),
            Gold = Color.FromArgb(249, 194, 92), Green = Color.FromArgb(176, 209, 160);
        readonly Store store;
        Settings settings;
        string category = "All mods";
        readonly Dictionary<string, Button> navigation = new Dictionary<string, Button>();
        DataGridView grid;
        Button launch, import, toggle, tool, configure, openMods, refreshMods, issuesButton, session;
        Label title, subtitle, detailTitle, detailKind, detailBody, detailStatus, footer, inventory;
        List<string> issues = new List<string>();
        PictureBox preview;
        bool busy, refreshing;
        Mod Selected {
            get { return grid.CurrentRow == null ? null : grid.CurrentRow.Tag as Mod; }
        }
        public Launcher(Store source = null) {
            store = source ?? new Store();
            string startupMessage = "";
            try { settings = store.Load(); } catch (Exception error) {
                settings = new Settings(); startupMessage = "Could not read saved settings. " + error.Message;
            }
            SuspendLayout();
            Text = "Groundwork Mod Launcher";
            StartPosition = FormStartPosition.CenterScreen;
            MinimumSize = new Size(930, 610);
            Size = new Size(1200, 750);
            BackColor = BaseColor; ForeColor = Ink;
            Font = new Font("Segoe UI", 10f);
            AutoScaleMode = AutoScaleMode.Dpi;
            Build();
            ShowCategory("All mods");
            if (startupMessage != "") footer.Text = startupMessage;
            ResumeLayout(true);
            Shown += async delegate { await RefreshLibrary(true); };
        }
        static Label TextLabel(string text, float size, Color color, FontStyle weight = FontStyle.Regular) {
            return new Label { Text = text, ForeColor = color,
                Font = new Font("Segoe UI", size, weight), AutoSize = true,
                Margin = new Padding(0), BackColor = Color.Transparent };
        }
        static Button Action(string text, bool primary = false) {
            var b = new Button { Text = text, AutoSize = true, Height = 39, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(13, 0, 13, 0), FlatStyle = FlatStyle.Flat,
                BackColor = primary ? Gold : Line, ForeColor = primary ? BaseColor : Ink,
                Font = new Font("Segoe UI Semibold", 10f), Margin = new Padding(0, 0, 8, 0) };
            b.FlatAppearance.BorderSize = 0;
            b.FlatAppearance.MouseOverBackColor = primary ? Color.FromArgb(255, 213, 135) : Color.FromArgb(61, 76, 67);
            return b;
        }
        void Build() {
            var frame = new TableLayoutPanel { Dock = DockStyle.Fill, Margin = new Padding(0),
                ColumnCount = 2, RowCount = 1, BackColor = BaseColor };
            frame.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 233));
            frame.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            Controls.Add(frame);
            var rail = new TableLayoutPanel { Dock = DockStyle.Fill, Margin = new Padding(0),
                Padding = new Padding(17, 19, 17, 18), BackColor = Sidebar, ColumnCount = 1, RowCount = 3 };
            rail.RowStyles.Add(new RowStyle(SizeType.Absolute, 107));
            rail.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            rail.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
            frame.Controls.Add(rail, 0, 0);
            var brand = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown,
                WrapContents = false, Margin = Padding.Empty };
            var mark = new Panel { Width = 37, Height = 34, Margin = new Padding(0, 0, 0, 7), BackColor = Gold };
            mark.Paint += delegate(object sender, PaintEventArgs e) {
                using (var pen = new Pen(BaseColor, 3)) {
                    e.Graphics.DrawLines(pen, new [] { new Point(7,23), new Point(13,13), new Point(19,19), new Point(28,9) });
                    e.Graphics.DrawLine(pen, 7, 28, 29, 28);
                }
            };
            brand.Controls.Add(mark);
            brand.Controls.Add(TextLabel("GROUNDWORK", 13, Ink, FontStyle.Bold));
            brand.Controls.Add(TextLabel("Mod Launcher", 10, Fade));
            rail.Controls.Add(brand, 0, 0);
            var menu = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown,
                WrapContents = false, Margin = Padding.Empty, AutoScroll = true };
            foreach (string entry in new [] {"All mods"}.Concat(Store.Categories)) {
                string value = entry;
                var nav = Action(entry);
                nav.AutoSize = false; nav.Size = new Size(197, 41); nav.TextAlign = ContentAlignment.MiddleLeft;
                nav.Padding = new Padding(12, 0, 4, 0);
                nav.Margin = new Padding(0, 0, 0, 5);
                nav.Click += delegate { ShowCategory(value); };
                menu.Controls.Add(nav); navigation[value] = nav;
            }
            rail.Controls.Add(menu, 0, 1);
            configure = Action("Settings");
            configure.AutoSize = false; configure.Dock = DockStyle.Fill;
            configure.Margin = new Padding(0, 8, 0, 0);
            configure.Click += delegate { OpenSettings(); };
            rail.Controls.Add(configure, 0, 2);

            var content = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 3, ColumnCount = 1,
                Padding = new Padding(25, 21, 25, 17), Margin = Padding.Empty };
            content.RowStyles.Add(new RowStyle(SizeType.Absolute, 106));
            content.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            content.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
            frame.Controls.Add(content, 1, 0);
            var heading = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 3,
                Margin = Padding.Empty };
            heading.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            heading.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            heading.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
            heading.RowStyles.Add(new RowStyle(SizeType.Absolute, 25));
            heading.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            title = TextLabel("", 25, Ink, FontStyle.Bold);
            subtitle = TextLabel("", 10, Fade);
            heading.Controls.Add(title, 0, 0); heading.Controls.Add(subtitle, 0, 1);
            import = Action("Import mods…"); import.Anchor = AnchorStyles.Right | AnchorStyles.Top;
            import.Click += async delegate { await ImportMods(); };
            var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = false,
                Margin = Padding.Empty, FlowDirection = FlowDirection.LeftToRight };
            openMods = Action("Open Mods");
            openMods.Click += delegate {
                try { Process.Start("explorer.exe", "\"" + store.EnsureModsFolder(settings) + "\""); }
                catch (Exception error) { footer.Text = error.Message; }
            };
            refreshMods = Action("Refresh");
            refreshMods.Click += async delegate { await RefreshLibrary(false); };
            actions.Controls.AddRange(new Control[] { openMods, refreshMods, import });
            heading.Controls.Add(actions, 1, 0);
            inventory = TextLabel("", 10, Green, FontStyle.Bold);
            inventory.AccessibleName = "Installed mods and status counts";
            heading.Controls.Add(inventory, 0, 2);
            heading.SetColumnSpan(inventory, 2);
            issuesButton = new Button { Text = "Folder issues", AutoSize = true, ForeColor = Gold,
                FlatStyle = FlatStyle.Flat, Visible = false, Anchor = AnchorStyles.Top | AnchorStyles.Right };
            issuesButton.FlatAppearance.BorderSize = 0;
            issuesButton.Click += delegate { ShowMessages("Mods folder issues", issues); };
            heading.Controls.Add(issuesButton, 1, 1);
            content.Controls.Add(heading, 0, 0);

            var work = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2,
                RowCount = 1, Margin = Padding.Empty };
            work.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            work.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 275));
            content.Controls.Add(work, 0, 1);
            grid = new DataGridView { Dock = DockStyle.Fill, BackgroundColor = PanelColor, BorderStyle = BorderStyle.None,
                GridColor = Line, CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
                EnableHeadersVisualStyles = false, ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None,
                AllowUserToAddRows = false, AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false, AllowUserToResizeColumns = false, ReadOnly = true,
                RowHeadersVisible = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                MultiSelect = false, Margin = new Padding(0, 0, 15, 0), AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                AccessibleName = "Mod packages" };
            grid.RowTemplate.Height = 44;
            grid.ColumnHeadersHeight = 37;
            grid.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle { BackColor = Sidebar, ForeColor = Fade,
                Font = new Font("Segoe UI Semibold", 10f), Padding = new Padding(8, 0, 0, 0) };
            grid.DefaultCellStyle = new DataGridViewCellStyle { BackColor = PanelColor, ForeColor = Ink,
                SelectionBackColor = Color.FromArgb(55, 73, 61), SelectionForeColor = Ink, Padding = new Padding(8, 0, 0, 0) };
            grid.Columns.Add("name", "Mod");
            grid.Columns.Add("category", "Category");
            grid.Columns.Add("status", "Status");
            grid.Columns[0].FillWeight = 127; grid.Columns[1].FillWeight = 99; grid.Columns[2].FillWeight = 74;
            foreach (DataGridViewColumn col in grid.Columns) col.SortMode = DataGridViewColumnSortMode.NotSortable;
            grid.SelectionChanged += delegate { if (!refreshing) ShowDetail(); };
            grid.KeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.KeyCode == Keys.Space) { Toggle(); e.SuppressKeyPress = true; }
            };
            work.Controls.Add(grid, 0, 0);
            var details = new FlowLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty,
                Padding = new Padding(15), FlowDirection = FlowDirection.TopDown, WrapContents = false,
                BackColor = PanelColor, AutoScroll = true };
            preview = new PictureBox { Size = new Size(241, 146), SizeMode = PictureBoxSizeMode.Zoom,
                BackColor = Sidebar, Margin = new Padding(0, 0, 0, 12) };
            details.Controls.Add(preview);
            detailKind = TextLabel("", 9, Green, FontStyle.Bold);
            detailTitle = TextLabel("", 16, Ink, FontStyle.Bold);
            detailStatus = TextLabel("", 10, Gold);
            detailBody = TextLabel("", 10, Fade);
            foreach (var label in new [] {detailKind, detailTitle, detailStatus, detailBody}) {
                label.MaximumSize = new Size(240, 0); label.Margin = new Padding(0, 0, 0, 10);
                details.Controls.Add(label);
            }
            toggle = Action("Enable"); toggle.Click += delegate { Toggle(); };
            tool = Action("Show package"); tool.Click += delegate { OpenSelected(); };
            details.Controls.Add(toggle); details.Controls.Add(tool);
            toggle.Margin = new Padding(0, 2, 0, 7);
            work.Controls.Add(details, 1, 0);

            var bottom = new TableLayoutPanel { Dock = DockStyle.Fill, Margin = new Padding(0, 11, 0, 0),
                ColumnCount = 3, RowCount = 1 };
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            footer = new Label { Dock = DockStyle.Fill, ForeColor = Fade, AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft, Margin = Padding.Empty };
            session = Action("Session mods");
            session.AccessibleName = "Inspect the selected game session mods";
            session.Anchor = AnchorStyles.Right;
            session.Click += delegate {
                if (MapMode) {
                    try {
                        bool legacy, withVehicles, cancelled;
                        string difficulty;
                        PickMap(settings.Mods.Where(m => m.Enabled && m.Category == "Maps").ToList(),
                            settings.Mods.Where(m => m.Enabled && !String.IsNullOrEmpty(m.MapTarget)).ToList(),
                            SessionVehicles(), out legacy, out withVehicles, out difficulty, out cancelled, true);
                    } catch (Exception error) { ShowMessages("Could not inspect session", new [] {error.Message}); }
                    return;
                }
                ShowVehicleSession();
            };
            session.Margin = new Padding(10, 0, 17, 0);
            launch = Action("Launch game", true);
            launch.Margin = Padding.Empty; launch.Anchor = AnchorStyles.Right;
            launch.Click += async delegate { await Launch(); };
            bottom.Controls.Add(footer, 0, 0); bottom.Controls.Add(session, 1, 0); bottom.Controls.Add(launch, 2, 0);
            content.Controls.Add(bottom, 0, 2);
        }
        void ShowVehicleSession() {
            var selected = SessionVehicles();
            bool stock = selected.Count == 0;
            using (var dialog = new Form { Text = "Selected session", StartPosition = FormStartPosition.CenterParent,
                BackColor = Sidebar, ForeColor = Ink, ClientSize = new Size(535, 368), Padding = new Padding(18),
                MinimumSize = new Size(430, 320), MinimizeBox = false, MaximizeBox = false }) {
                var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4 };
                layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
                layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                layout.Controls.Add(TextLabel(stock ? "Stock game" : "Vehicle session · Slot " + settings.Slot,
                    17, Ink, FontStyle.Bold), 0, 0);
                var status = TextLabel(stock ? "Stock vehicles and saves are available." :
                    selected.Count + (selected.Count == 1 ? " selected package" : " selected packages"), 10, Fade);
                status.Margin = new Padding(0, 6, 0, 12);
                layout.Controls.Add(status, 0, 1);
                var list = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true,
                    HeaderStyle = ColumnHeaderStyle.Nonclickable, BackColor = PanelColor, ForeColor = Ink,
                    BorderStyle = BorderStyle.None, AccessibleName = "Selected session packages" };
                list.Columns.Add("Package", 290);
                list.Columns.Add("Role", 145);
                foreach (var mod in selected.OrderBy(mod => mod.Category == "Vehicles" ? 0 : 1)
                        .ThenBy(mod => mod.Name, StringComparer.CurrentCultureIgnoreCase))
                    list.Items.Add(new ListViewItem(new[] {mod.Name,
                        mod.RuntimeRole == "aggregate-tipper-pto" ? "Required tool" : "Vehicle"}));
                var warning = TextLabel("No mods selected for this launch.", 10, Fade);
                warning.Anchor = AnchorStyles.None;
                if (stock) layout.Controls.Add(warning, 0, 2);
                else layout.Controls.Add(list, 0, 2);
                if (selected.Any(RequiresPto) && !selected.Contains(Pto())) {
                    status.Text = "Groundwork PTO must be enabled.";
                    status.ForeColor = Gold;
                }
                var close = Action("Close");
                close.Anchor = AnchorStyles.Right;
                close.Margin = new Padding(0, 12, 0, 0);
                close.DialogResult = DialogResult.Cancel;
                layout.Controls.Add(close, 0, 3);
                dialog.Controls.Add(layout); dialog.CancelButton = close; dialog.AcceptButton = close;
                dialog.ShowDialog(this);
            }
        }
        static bool InGame(Mod mod) { return mod.Category == "Vehicles" || WorldMod(mod) ||
            mod.RuntimeRole == "aggregate-tipper-pto"; }
        static bool WorldMod(Mod mod) { return mod.Category == "Maps" || !String.IsNullOrEmpty(mod.MapTarget); }
        static bool RunnableTool(Mod mod) {
            if (mod.Category != "Scripts / Tools") return false;
            switch (Path.GetExtension(mod.File).ToLowerInvariant()) {
                case ".exe": case ".cmd": case ".bat": case ".ps1": return true;
                default: return false;
            }
        }
        bool MapMode {
            get { return category == "Maps" || MapPlacements.Categories.Contains(category) ||
                    (category == "All mods" && Selected != null && WorldMod(Selected)); }
        }
        static string Capability(string category) {
            switch (category) {
                case "Maps": return "Launch an enabled map in Steam 0.1.4.8 or open the legacy 0.1.4.7 map menu.";
                case "Vehicles": return "Enabled packages appear in the Machine Dealer on supported Steam builds.";
                case "Scripts / Tools": return "Run standalone tools and scripts on demand. Keep supporting assets in your collection.";
                case "Items": return "Enable packages that place stock items on a target map.";
                case "Production Facilities": return "Enable packages that place native trommels and conveyors on a target map.";
                case "Prefabs": return "Enable packages that place stock prefab assets on a target map.";
                default: return "Manage your library and choose what to launch.";
            }
        }
        void ShowCategory(string value) {
            category = value;
            foreach (var item in navigation) {
                item.Value.BackColor = item.Key == category ? Gold : Sidebar;
                item.Value.ForeColor = item.Key == category ? BaseColor : Ink;
            }
            title.Text = value;
            subtitle.Text = Capability(value);
            RefreshRows();
        }
        void RefreshRows() {
            var last = Selected;
            refreshing = true;
            grid.Rows.Clear();
            foreach (var mod in settings.Mods.Where(m => category == "All mods" || m.Category == category)
                     .OrderBy(m => m.Name, StringComparer.CurrentCultureIgnoreCase)) {
                int row = grid.Rows.Add(mod.Name, mod.Category, InGame(mod) ? (mod.Enabled ? "Enabled" : "Disabled") :
                    RunnableTool(mod) ? "On demand" : "Stored");
                grid.Rows[row].Tag = mod;
                grid.Rows[row].Cells[2].Style.ForeColor = mod.Enabled ? Green : Fade;
                if (last != null && last.Id == mod.Id && last.Category == mod.Category) grid.CurrentCell = grid.Rows[row].Cells[0];
            }
            refreshing = false;
            ShowDetail();
        }
        void ShowDetail() {
            var mod = Selected;
            detailTitle.Text = mod == null ? "No packages here" : mod.Name;
            detailKind.Text = mod == null ? "" : mod.Category;
            detailStatus.Text = mod == null ? "" : InGame(mod) ? (mod.Enabled ? "Enabled for launch" : "Disabled")
                : mod.Category == "Scripts / Tools" ? "On-demand tools and files" : "Library only";
            detailBody.Text = Capability(category == "All mods" && mod != null ? mod.Category : category);
            if (mod != null && !String.IsNullOrEmpty(mod.MapTarget))
                detailBody.Text += "\r\n\r\nTarget map: " + mod.MapTarget;
            if (mod != null && mod.RuntimeRole == "aggregate-tipper-pto")
                detailBody.Text = "Required by the UK Aggregate Tipper. Enable it for shared vehicle sessions.";
            if (mod != null && (mod.Requires ?? new string[0]).Contains("groundwork-pto")) {
                var dependency = Pto();
                detailBody.Text += "\r\n\r\nRequires Groundwork PTO: " +
                    (dependency == null ? "missing" : dependency.Enabled ? "enabled" : "disabled");
            }
            string art = mod != null && mod.Id == "volvo-l120h" && mod.Category == "Vehicles"
                ? Path.Combine(store.Project, "rea-backends", "Per-machine-playtest", "Volvo L120H Dealer.png") : "";
            if (!String.Equals(preview.Tag as string, art, StringComparison.Ordinal)) {
                var old = preview.Image; preview.Image = null;
                if (old != null) old.Dispose();
                if (File.Exists(art)) {
                    try { using (var image = Image.FromFile(art)) preview.Image = new Bitmap(image); }
                    catch (ArgumentException) { }
                }
                preview.Tag = art;
            }
            preview.Visible = preview.Image != null;
            toggle.Visible = mod != null && InGame(mod);
            toggle.Text = mod != null && mod.Enabled ? "Disable" : "Enable";
            bool runnable = mod != null && RunnableTool(mod);
            tool.Visible = mod != null;
            tool.Text = runnable ? (Path.GetExtension(mod.File).Equals(".exe", StringComparison.OrdinalIgnoreCase) ? "Run tool" : "Run script")
                : "Show package";
            bool maps = MapMode;
            int enabled = settings.Mods.Count(m => m.Enabled && (maps ? WorldMod(m) : m.Category == "Vehicles"));
            launch.Text = maps ? "Launch map game" : enabled > 0 ? "Launch game" : "Launch stock game";
            int selected = maps ? enabled : SessionVehicles().Count;
            session.Text = maps ? "Session mods" : "Session mods (" + selected + ")";
            session.Enabled = !busy;
            launch.Enabled = !busy && (!maps || enabled != 0);
            int installed = settings.Mods.Count;
            int active = settings.Mods.Count(m => InGame(m) && m.Enabled);
            int disabled = settings.Mods.Count(m => InGame(m) && !m.Enabled);
            inventory.Text = installed + " installed  ·  " + active + " enabled  ·  " + disabled + " disabled  ·  " +
                (installed - active - disabled) + " on demand or stored";
            issuesButton.Visible = issues.Count > 0;
            issuesButton.Text = issues.Count + (issues.Count == 1 ? " folder issue" : " folder issues");
            toggle.Enabled = tool.Enabled = import.Enabled = configure.Enabled =
                openMods.Enabled = refreshMods.Enabled = issuesButton.Enabled = !busy;
        }
        Mod Pto() {
            return settings.Mods.FirstOrDefault(m => m.Id == "groundwork-pto" && m.RuntimeRole == "aggregate-tipper-pto");
        }
        List<Mod> SessionVehicles() {
            var vehicles = settings.Mods.Where(mod => mod.Enabled && mod.Category == "Vehicles").ToList();
            var pto = Pto();
            if (vehicles.Any(RequiresPto) && pto != null && pto.Enabled)
                vehicles.Add(pto);
            return vehicles;
        }
        static string DescribeMod(Mod mod) {
            string kind = mod.RuntimeRole == "aggregate-tipper-pto" ? "Required tool" : mod.Category;
            return mod.Name + "  ·  " + kind;
        }
        static bool RequiresPto(Mod mod) {
            return (mod.Requires ?? new string[0]).Contains("groundwork-pto");
        }
        void Toggle() {
            var mod = Selected;
            if (busy || mod == null || !InGame(mod)) return;
            bool enable = !mod.Enabled;
            var dependency = Pto();
            if (enable && RequiresPto(mod) && dependency == null) {
                footer.Text = "Install Groundwork PTO before enabling the UK Aggregate Tipper.";
                return;
            }
            if (!enable && mod == dependency && settings.Mods.Any(m => m.Enabled && RequiresPto(m))) {
                footer.Text = "Disable the UK Aggregate Tipper before disabling its PTO.";
                return;
            }
            bool previousDependency = dependency != null && dependency.Enabled;
            mod.Enabled = enable;
            if (enable && RequiresPto(mod)) dependency.Enabled = true;
            try { store.Save(settings); } catch (Exception error) {
                mod.Enabled = !enable;
                if (dependency != null && dependency != mod) dependency.Enabled = previousDependency;
                footer.Text = error.Message;
            }
            RefreshRows();
        }
        async Task RefreshLibrary(bool migrate) {
            if (busy) return;
            busy = true; footer.Text = "Checking the Mods folder…"; ShowDetail();
            try {
                issues = await Task.Run(() => store.RefreshLibrary(settings, migrate));
                store.Save(settings);
                footer.Text = store.ModsFolder(settings);
            } catch (Exception error) {
                footer.Text = "Could not refresh Mods. " + error.Message;
            } finally { busy = false; RefreshRows(); }
        }
        async Task ImportMods() {
            if (busy) return;
            string[] paths;
            using (var picker = new OpenFileDialog { Title = "Import Groundwork mods", Multiselect = true, CheckFileExists = true,
                Filter = "Groundwork packages|*.gwsvehicle;*.groundwork-simulator-map;*.gwsmod|All files|*.*", FilterIndex = 1 }) {
                if (picker.ShowDialog(this) != DialogResult.OK) return;
                paths = picker.FileNames;
            }
            string target = category;
            busy = true; footer.Text = "Validating and copying packages…"; ShowDetail();
            var previous = settings.Mods.ToList();
            var pending = settings.PendingImports;
            try {
                var errors = new List<string>();
                var entries = await Task.Run(() => {
                    var good = new List<Mod>();
                    foreach (string path in paths) {
                        try { good.Add(store.Import(path, target, settings)); }
                        catch (Exception error) { errors.Add(Path.GetFileName(path) + ": " + error.Message); }
                    }
                    return good;
                });
                foreach (var mod in entries) {
                    var old = settings.Mods.FirstOrDefault(m => m.Category == mod.Category && m.Id == mod.Id);
                    if (old != null) { mod.Enabled = old.Enabled; settings.Mods.Remove(old); }
                    settings.Mods.Add(mod);
                }
                if (entries.Count != 0) {
                    issues = await Task.Run(() => store.RefreshLibrary(settings, false));
                    var dependency = Pto();
                    foreach (var trailer in settings.Mods.Where(RequiresPto)) {
                        if (dependency == null) trailer.Enabled = false;
                        else if (trailer.Enabled) dependency.Enabled = true;
                    }
                    store.Save(settings);
                }
                footer.Text = entries.Count + " imported" + (errors.Count == 0 ? "." : " · " + errors.Count + " could not be imported.");
                if (errors.Count != 0) ShowMessages("Import results", errors);
                if (entries.Count != 0 && target != "All mods" && entries.All(m => m.Category == entries[0].Category))
                    category = entries[0].Category;
            } catch (Exception error) {
                settings.Mods = previous; settings.PendingImports = pending; footer.Text = error.Message;
            }
            finally { busy = false; ShowCategory(category); }
        }
        void ShowMessages(string heading, IEnumerable<string> messages) {
            using (var dialog = new Form { Text = heading, StartPosition = FormStartPosition.CenterParent,
                BackColor = Sidebar, ForeColor = Ink, Size = new Size(600, 330), Padding = new Padding(15),
                MinimizeBox = false, MaximizeBox = false }) {
                var textbox = new TextBox { Dock = DockStyle.Fill, Multiline = true, ScrollBars = ScrollBars.Vertical,
                    ReadOnly = true, BackColor = PanelColor, ForeColor = Ink, Text = String.Join("\r\n\r\n", messages) };
                var close = Action("Close"); close.Dock = DockStyle.Bottom;
                close.Click += delegate { dialog.Close(); };
                dialog.Controls.Add(textbox); dialog.Controls.Add(close); dialog.ShowDialog(this);
            }
        }
        void OpenSelected() {
            var mod = Selected;
            if (busy || mod == null) return;
            try {
                if (!File.Exists(mod.File)) throw new IOException("The package file is missing. Import it again.");
                string directory = Path.GetDirectoryName(mod.File);
                if (!RunnableTool(mod)) Process.Start("explorer.exe", "/select,\"" + mod.File + "\"");
                else if (Path.GetExtension(mod.File).Equals(".ps1", StringComparison.OrdinalIgnoreCase)) {
                    string pwsh = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe");
                    Process.Start(new ProcessStartInfo(pwsh, "-NoProfile -File \"" + mod.File + "\"") {
                        WorkingDirectory = directory, UseShellExecute = false
                    });
                } else Process.Start(new ProcessStartInfo(mod.File) { WorkingDirectory = directory, UseShellExecute = true });
            } catch (Exception error) { footer.Text = error.Message; }
        }
        Mod PickMap(List<Mod> maps, List<Mod> placements, List<Mod> vehicles, out bool legacy, out bool withVehicles,
                    out string difficulty, out bool cancelled, bool previewOnly = false) {
            legacy = false; withVehicles = false; cancelled = true; difficulty = "normal";
            var choices = maps.OrderBy(m => m.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            // A null map represents the stock world with the selected placements.
            string stockSlug = "";
            if (placements.Any(m => m.MapTarget == "main-map-v2" || m.MapTarget == "main-map")) {
                var stockMap = Path.Combine(settings.Game, "assets", "maps", "main-map.groundwork-simulator-map");
                if (File.Exists(stockMap)) stockSlug = MapPlacements.Slug(stockMap);
                if (placements.Any(m => m.MapTarget == stockSlug)) choices.Add(null);
            }
            var missing = placements.Select(item => item.MapTarget).Distinct().Where(slug =>
                slug != "main-map-v2" && slug != "main-map" && !maps.Any(map => map.Id == slug)).ToList();
            if (missing.Count != 0) {
                ShowMessages("Enable the required maps", missing.Select(slug => "Missing enabled map: " + slug));
                return null;
            }
            using (var dialog = new Form { Text = previewOnly ? "Map session mods" : "Launch a map", StartPosition = FormStartPosition.CenterParent,
                BackColor = Sidebar, ForeColor = Ink, Size = new Size(560, 444), Padding = new Padding(18),
                FormBorderStyle = FormBorderStyle.FixedDialog, MinimizeBox = false, MaximizeBox = false }) {
                var fields = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown,
                    WrapContents = false, Margin = Padding.Empty };
                fields.Controls.Add(TextLabel("Map and save", 15, Ink, FontStyle.Bold));
                var select = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 475 };
                foreach (var map in choices) {
                    string slug = map == null ? stockSlug : map.Id;
                    int count = placements.Count(mod => mod.MapTarget == slug);
                    string name = map == null ? "Stock map" : map.Name;
                    select.Items.Add(name + (count == 0 ? "" : " · " + count + " placement " +
                        (count == 1 ? "package" : "packages")));
                }
                if (!String.IsNullOrWhiteSpace(settings.MapRuntime))
                    select.Items.Add("Open legacy 0.1.4.7 map menu");
                if (select.Items.Count == 0) {
                    ShowMessages("No map selected", new [] {"Enable a map or a placement package for the installed stock map."});
                    return null;
                }
                select.SelectedIndex = Math.Max(0, choices.IndexOf(Selected));
                fields.Controls.Add(select);
                fields.Controls.Add(TextLabel("Difficulty for a new world", 10, Fade));
                var mode = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 155 };
                mode.Items.AddRange(new object[] {"Normal", "Easy", "Realistic", "Creative"});
                mode.SelectedIndex = 0;
                fields.Controls.Add(mode);
                int vehicleCount = vehicles.Count(mod => mod.Category == "Vehicles");
                var vehicleOption = new CheckBox { Text = "Include enabled vehicle mods (" + vehicleCount + ")",
                    AutoSize = true, Visible = vehicleCount > 0, Checked = vehicleCount > 0, ForeColor = Ink };
                fields.Controls.Add(vehicleOption);
                fields.Controls.Add(TextLabel("Packages for this session", 11, Ink, FontStyle.Bold));
                var packageList = new ListBox { Width = 475, Height = 122, IntegralHeight = false,
                    BackColor = PanelColor, ForeColor = Ink, HorizontalScrollbar = true,
                    AccessibleName = "Packages for this session" };
                fields.Controls.Add(packageList);
                Action update = delegate {
                    bool legacyChoice = select.SelectedIndex == choices.Count;
                    vehicleOption.Enabled = mode.Enabled = !legacyChoice;
                    packageList.Items.Clear();
                    if (legacyChoice) {
                        packageList.Items.AddRange(maps.Concat(placements).Select(DescribeMod).ToArray());
                        return;
                    }
                    var map = choices[select.SelectedIndex];
                    string slug = map == null ? stockSlug : map.Id;
                    packageList.Items.Add(map == null ? "Stock map" : DescribeMod(map));
                    packageList.Items.AddRange(placements.Where(mod => mod.MapTarget == slug).Select(DescribeMod).ToArray());
                    if (vehicleOption.Checked)
                        packageList.Items.AddRange(vehicles.Select(DescribeMod).ToArray());
                };
                select.SelectedIndexChanged += delegate { update(); };
                vehicleOption.CheckedChanged += delegate { update(); };
                update();
                var go = Action(previewOnly ? "Close" : "Launch map", true);
                go.DialogResult = previewOnly ? DialogResult.Cancel : DialogResult.OK;
                fields.Controls.Add(go); dialog.AcceptButton = go;
                dialog.Controls.Add(fields);
                if (dialog.ShowDialog(this) != DialogResult.OK) return null;
                legacy = select.SelectedIndex == choices.Count;
                withVehicles = !legacy && vehicleOption.Checked;
                cancelled = false;
                difficulty = ((string)mode.SelectedItem).ToLowerInvariant();
                return legacy ? null : choices[select.SelectedIndex];
            }
        }

        async Task Launch() {
            if (busy) return;
            bool maps = MapMode;
            var mods = settings.Mods.Where(m => m.Enabled && (maps ? WorldMod(m) : m.Category == "Vehicles")).ToList();
            busy = true; footer.Text = "Preparing game files…"; ShowDetail();
            try {
                if (Process.GetProcesses().Any(p => p.MainWindowTitle == "Groundwork Simulator"))
                    throw new InvalidOperationException("Close Groundwork before starting another session.");
                bool legacy = false, withVehicles = false, cancelled;
                string difficulty = "normal";
                var mapsEnabled = mods.Where(m => m.Category == "Maps").ToList();
                var placements = mods.Where(m => !String.IsNullOrEmpty(m.MapTarget)).ToList();
                Mod choice = null;
                var vehicles = SessionVehicles();
                if (maps) {
                    choice = PickMap(mapsEnabled, placements, vehicles, out legacy, out withVehicles, out difficulty, out cancelled);
                    if (cancelled) { footer.Text = "Map launch cancelled."; return; }
                    if (!withVehicles) vehicles.Clear();
                }
                if (vehicles.Any(RequiresPto) && !vehicles.Contains(Pto()))
                    throw new InvalidOperationException("Enable Groundwork PTO for the UK Aggregate Tipper.");
                if (mods.Concat(vehicles).Any(m => !File.Exists(m.File)))
                    throw new IOException("An enabled package is missing. Refresh the Mods folder before launching.");
                bool vehicleSlot = !maps && vehicles.Count > 0;
                if (vehicleSlot && !store.CheckVehicleSave(settings.Slot, vehicles) && !ConfirmSavedMods(vehicles)) {
                    footer.Text = "Launch cancelled.";
                    return;
                }
                string path = await Task.Run(() => maps ? (legacy ? store.PrepareMaps(settings, mapsEnabled, placements) :
                    store.PrepareCurrentMap(settings, choice, placements, vehicles)) :
                    vehicles.Count > 0 ? store.PrepareVehicles(settings, vehicles) : Path.Combine(settings.Game, "game.exe"));
                string options = " --window-size " + settings.Window + (settings.Safe ? " --safe-mode" : "");
                string args = maps ? (legacy ? "" : "--no-menu --slot 1 --difficulty " + difficulty + options) :
                    mods.Count == 0 ? "" : "--no-menu --slot " + settings.Slot + " --difficulty creative" + options;
                if (vehicleSlot) store.RecordVehicleSave(settings.Slot, vehicles);
                Process.Start(new ProcessStartInfo(path, args) { WorkingDirectory = Path.GetDirectoryName(path), UseShellExecute = false });
                footer.Text = legacy ? "Game started. Choose your map in New Game." :
                    maps ? "Groundwork 0.1.4.8 map session started." : "Groundwork started.";
            } catch (Exception error) {
                footer.Text = error.Message; ShowMessages("Could not start Groundwork", new [] {error.Message});
            } finally { busy = false; ShowDetail(); }
        }
        bool ConfirmSavedMods(List<Mod> vehicles) {
            using (var dialog = new Form { Text = "Check saved mods", StartPosition = FormStartPosition.CenterParent,
                BackColor = Sidebar, ForeColor = Ink, ClientSize = new Size(535, 276), Padding = new Padding(17),
                FormBorderStyle = FormBorderStyle.FixedDialog, MinimizeBox = false, MaximizeBox = false }) {
                var fields = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown,
                    WrapContents = false, Margin = Padding.Empty };
                var warning = TextLabel("Slot " + settings.Slot + " predates mod tracking. Launch only if this list matches the save. " +
                    "A missing vehicle package can prevent a saved vehicle from loading.", 10, Ink);
                warning.MaximumSize = new Size(488, 0);
                fields.Controls.Add(warning);
                var list = new ListBox { Width = 488, Height = 120, BackColor = PanelColor, ForeColor = Ink,
                    AccessibleName = "Selected mods" };
                list.Items.AddRange(vehicles.Select(DescribeMod).ToArray());
                fields.Controls.Add(list);
                var buttons = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
                var cancel = Action("Cancel"); cancel.DialogResult = DialogResult.Cancel;
                var launchConfirmed = Action("Launch with these mods", true); launchConfirmed.DialogResult = DialogResult.OK;
                buttons.Controls.Add(cancel);
                buttons.Controls.Add(launchConfirmed);
                fields.Controls.Add(buttons); dialog.Controls.Add(fields);
                dialog.CancelButton = cancel; dialog.AcceptButton = cancel;
                return dialog.ShowDialog(this) == DialogResult.OK;
            }
        }
        void OpenSettings() {
            if (busy) return;
            using (var dialog = new Form { Text = "Launcher settings", StartPosition = FormStartPosition.CenterParent,
                BackColor = Sidebar, ForeColor = Ink, Size = new Size(735, 400), Padding = new Padding(20),
                FormBorderStyle = FormBorderStyle.FixedDialog, MinimizeBox = false, MaximizeBox = false }) {
                var table = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 8, ColumnCount = 3 };
                table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 160));
                table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 86));
                for (int i = 0; i < 5; i++) table.RowStyles.Add(new RowStyle(SizeType.Absolute, 39));
                table.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
                table.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
                table.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
                dialog.Controls.Add(table);
                var game = FolderField(table, 0, "Steam game folder", settings.Game, dialog);
                var map = FolderField(table, 1, "Legacy map copy (optional)", settings.MapRuntime, dialog);
                var slot = new NumericUpDown { Minimum = 1, Maximum = 10, Value = Math.Min(10, Math.Max(1, settings.Slot)), Width = 70 };
                var size = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 145 };
                size.Items.AddRange(Store.Sizes); size.SelectedItem = Store.Sizes.Contains(settings.Window) ? settings.Window : Store.Sizes[1];
                var safe = new CheckBox { AutoSize = true, Checked = settings.Safe, Text = "Start vehicle sessions in safe mode" };
                table.Controls.Add(TextLabel("Vehicle save slot", 10, Ink), 0, 2); table.Controls.Add(slot, 1, 2);
                table.Controls.Add(TextLabel("Vehicle window size", 10, Ink), 0, 3); table.Controls.Add(size, 1, 3);
                table.Controls.Add(safe, 1, 4);
                var guide = TextLabel("Steam 0.1.4.8 runs maps directly. Add a 0.1.4.7 folder here to reopen legacy map saves.", 9, Ink);
                guide.MaximumSize = new Size(560, 0);
                table.Controls.Add(guide, 0, 5); table.SetColumnSpan(guide, 2);
                var setup = Action("Map setup"); table.Controls.Add(setup, 2, 5);
                var message = TextLabel("", 9, Gold); message.MaximumSize = new Size(600, 0);
                table.Controls.Add(message, 0, 6); table.SetColumnSpan(message, 3);
                setup.Click += delegate {
                    try {
                        Process.Start(new ProcessStartInfo(
                            "https://github.com/AshleyJ1994/groundwork-mod-launcher/blob/main/docs/INSTALLING-MODS.md#map-game-folder-0147") {
                            UseShellExecute = true
                        });
                    } catch (Exception error) { message.Text = error.Message; }
                };
                var apply = Action("Save settings", true); table.Controls.Add(apply, 1, 7);
                apply.Click += async delegate {
                    try {
                        if (!File.Exists(Path.Combine(game.Text, "game.exe"))) throw new IOException("Select the Steam folder containing game.exe.");
                        string steamFolder = Path.GetFullPath(game.Text);
                        string mapFolder = map.Text.Trim();
                        if (mapFolder.Length > 0) {
                            mapFolder = Path.GetFullPath(mapFolder);
                            if (String.Equals(steamFolder.TrimEnd('\\'), mapFolder.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                                throw new IOException("Choose a separate 0.1.4.7 folder for maps, outside your usual Steam game folder.");
                            if (!File.Exists(Path.Combine(mapFolder, "game.exe")) ||
                                !File.Exists(Path.Combine(mapFolder, "assets", "assets.pak")))
                                throw new IOException("Select the separate 0.1.4.7 folder containing game.exe and assets\\assets.pak.");
                        }
                        var next = new Settings { Game = steamFolder, MapRuntime = mapFolder,
                            Slot = (int)slot.Value, Window = (string)size.SelectedItem, Safe = safe.Checked,
                            Mods = settings.Mods, PendingImports = settings.PendingImports };
                        store.EnsureModsFolder(next);
                        bool changedGame = !String.Equals(store.ModsFolder(settings), store.ModsFolder(next),
                            StringComparison.OrdinalIgnoreCase);
                        store.Save(next); settings = next; dialog.Close(); await RefreshLibrary(changedGame);
                    } catch (Exception error) { message.Text = error.Message; }
                };
                dialog.AcceptButton = apply; dialog.ShowDialog(this);
            }
        }
        static TextBox FolderField(TableLayoutPanel table, int row, string label, string value, Form owner) {
            var text = new TextBox { Text = value, Dock = DockStyle.Fill, BackColor = PanelColor, ForeColor = Ink };
            var browse = Action("Browse");
            table.Controls.Add(TextLabel(label, 10, Ink), 0, row);
            table.Controls.Add(text, 1, row); table.Controls.Add(browse, 2, row);
            browse.Click += delegate {
                using (var picker = new FolderBrowserDialog { ShowNewFolderButton = false, SelectedPath = text.Text })
                    if (picker.ShowDialog(owner) == DialogResult.OK) text.Text = picker.SelectedPath;
            };
            return text;
        }
        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int length);
        protected override void OnHandleCreated(EventArgs e) {
            base.OnHandleCreated(e);
            int enabled = 1;
            DwmSetWindowAttribute(Handle, 20, ref enabled, sizeof(int));
        }
        [STAThread] static void Main() {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new Launcher());
        }
    }
}
