// AV Tray Controller – Windows-Tray-Tool für Mikrofone, Ton und Kameras
// https://github.com/  (Repository-Link hier eintragen)
// Lizenz: MIT – siehe LICENSE
//
// Funktionen: alle Mikrofone per Klick stumm/laut schalten,
// Ton stumm, Kameras ein/aus/umschalten, Geräte wählen, Lautstärke regeln,
// Sets und Klicks/Tastenkürzel als frei zusammenstellbare Befehlslisten, Overlay-Statusmeldungen.
// Kompilieren: build.bat ausführen (nutzt den in Windows enthaltenen C#-Compiler).

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Management;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("AV Tray Controller")]
[assembly: AssemblyProduct("AV Tray Controller")]
[assembly: AssemblyDescription("Control microphones, sound and cameras from the Windows tray")]
[assembly: AssemblyCopyright("Copyright © 2026 Andreas Stegmann – MIT-Lizenz")]
[assembly: AssemblyVersion("1.2.0.0")]
[assembly: AssemblyFileVersion("1.2.0.0")]

namespace AVTrayController
{
    // ======================= Windows Core Audio (COM) =======================

    enum EDataFlow { eRender = 0, eCapture = 1, eAll = 2 }
    enum ERole { eConsole = 0, eMultimedia = 1, eCommunications = 2 }

    [StructLayout(LayoutKind.Sequential)]
    struct PropertyKey { public Guid fmtid; public int pid; }

    [StructLayout(LayoutKind.Sequential)]
    struct PropVariant { public ushort vt; ushort r1, r2, r3; public IntPtr p; public IntPtr p2; }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    class MMDeviceEnumeratorComObject { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        void EnumAudioEndpoints(EDataFlow dataFlow, uint stateMask, out IMMDeviceCollection devices);
        void GetDefaultAudioEndpoint(EDataFlow dataFlow, ERole role, out IMMDevice device);
        void GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceCollection
    {
        void GetCount(out uint count);
        void Item(uint index, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        void Activate(ref Guid iid, uint clsCtx, IntPtr activationParams,
                      [MarshalAs(UnmanagedType.IUnknown)] out object iface);
        void OpenPropertyStore(int stgmAccess, out IPropertyStore store);
        void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        void GetState(out uint state);
    }

    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionManager2
    {
        void GetAudioSessionControl(IntPtr sessionGuid, uint flags, out IntPtr control);
        void GetSimpleAudioVolume(IntPtr sessionGuid, uint flags, out IntPtr volume);
        void GetSessionEnumerator(out IAudioSessionEnumerator sessions);
    }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionEnumerator
    {
        void GetCount(out int count);
        void GetSession(int index, out IAudioSessionControl2 session);
    }

    [ComImport, Guid("bfb7ff88-7239-4fc9-8fa2-07c950be9c6d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionControl2
    {
        void GetState(out int state);   // 1 = aktiv
        void GetDisplayName(out IntPtr name);
        void SetDisplayName(IntPtr name, IntPtr ctx);
        void GetIconPath(out IntPtr path);
        void SetIconPath(IntPtr path, IntPtr ctx);
        void GetGroupingParam(out Guid param);
        void SetGroupingParam(IntPtr param, IntPtr ctx);
        void RegisterAudioSessionNotification(IntPtr events);
        void UnregisterAudioSessionNotification(IntPtr events);
        void GetSessionIdentifier(out IntPtr id);
        void GetSessionInstanceIdentifier(out IntPtr id);
        void GetProcessId(out uint pid);
    }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStore
    {
        void GetCount(out uint count);
        void GetAt(uint index, out PropertyKey key);
        void GetValue(ref PropertyKey key, out PropVariant value);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioEndpointVolume
    {
        // Reihenfolge muss exakt der VTable entsprechen
        void RegisterControlChangeNotify(IntPtr notify);
        void UnregisterControlChangeNotify(IntPtr notify);
        void GetChannelCount(out uint count);
        void SetMasterVolumeLevel(float level, IntPtr ctx);
        void SetMasterVolumeLevelScalar(float level, IntPtr ctx);
        void GetMasterVolumeLevel(out float level);
        void GetMasterVolumeLevelScalar(out float level);
        void SetChannelVolumeLevel(uint channel, float level, IntPtr ctx);
        void SetChannelVolumeLevelScalar(uint channel, float level, IntPtr ctx);
        void GetChannelVolumeLevel(uint channel, out float level);
        void GetChannelVolumeLevelScalar(uint channel, out float level);
        void SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, IntPtr ctx);
        void GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }

    // Nicht offiziell dokumentiert, aber seit Windows 7 stabil – so setzt auch
    // die Windows-Systemsteuerung das Standardgerät.
    [ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPolicyConfig
    {
        [PreserveSig] int GetMixFormat(IntPtr a, IntPtr b);
        [PreserveSig] int GetDeviceFormat(IntPtr a, int b, IntPtr c);
        [PreserveSig] int ResetDeviceFormat(IntPtr a);
        [PreserveSig] int SetDeviceFormat(IntPtr a, IntPtr b, IntPtr c);
        [PreserveSig] int GetProcessingPeriod(IntPtr a, int b, IntPtr c, IntPtr d);
        [PreserveSig] int SetProcessingPeriod(IntPtr a, IntPtr b);
        [PreserveSig] int GetShareMode(IntPtr a, IntPtr b);
        [PreserveSig] int SetShareMode(IntPtr a, IntPtr b);
        [PreserveSig] int GetPropertyValue(IntPtr a, IntPtr b, IntPtr c);
        [PreserveSig] int SetPropertyValue(IntPtr a, IntPtr b, IntPtr c);
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, ERole role);
        [PreserveSig] int SetEndpointVisibility(IntPtr a, int b);
    }

    [ComImport, Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")]
    class PolicyConfigClient { }

    class DeviceInfo
    {
        public string Id;
        public string Name;
        public bool IsDefault;
    }

    static class Audio
    {
        const uint DEVICE_STATE_ACTIVE = 1;
        const uint CLSCTX_ALL = 23;
        static readonly Guid IID_IAudioEndpointVolume = new Guid("5CDF2C82-841E-4546-9722-0CF74078229A");
        static readonly PropertyKey PKEY_FriendlyName = new PropertyKey
        {
            fmtid = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), pid = 14
        };

        [DllImport("ole32.dll")] static extern int PropVariantClear(ref PropVariant pv);

        static void Release(object o) { if (o != null) Marshal.ReleaseComObject(o); }

        static void ForEachDevice(EDataFlow flow, Action<IMMDevice> action)
        {
            var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
            IMMDeviceCollection coll = null;
            try
            {
                enumerator.EnumAudioEndpoints(flow, DEVICE_STATE_ACTIVE, out coll);
                uint count;
                coll.GetCount(out count);
                for (uint i = 0; i < count; i++)
                {
                    IMMDevice dev = null;
                    try { coll.Item(i, out dev); action(dev); }
                    catch (COMException) { /* Gerät gerade nicht verfügbar */ }
                    finally { Release(dev); }
                }
            }
            finally { Release(coll); Release(enumerator); }
        }

        static void WithVolume(IMMDevice dev, Action<IAudioEndpointVolume> action)
        {
            object o = null;
            try
            {
                Guid iid = IID_IAudioEndpointVolume;
                dev.Activate(ref iid, CLSCTX_ALL, IntPtr.Zero, out o);
                action((IAudioEndpointVolume)o);
            }
            finally { Release(o); }
        }

        static void WithDevice(string id, Action<IMMDevice> action)
        {
            if (string.IsNullOrEmpty(id)) return;
            var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
            IMMDevice dev = null;
            try { enumerator.GetDevice(id, out dev); action(dev); }
            catch (COMException) { }
            finally { Release(dev); Release(enumerator); }
        }

        static string GetName(IMMDevice dev)
        {
            IPropertyStore store = null;
            try
            {
                dev.OpenPropertyStore(0 /* STGM_READ */, out store);
                var key = PKEY_FriendlyName;
                PropVariant pv;
                store.GetValue(ref key, out pv);
                string name = (pv.vt == 31 /* VT_LPWSTR */) ? Marshal.PtrToStringUni(pv.p) : null;
                PropVariantClear(ref pv);
                return name ?? L.T("device.unknown");
            }
            catch (COMException) { return L.T("device.unknown"); }
            finally { Release(store); }
        }

        // ---------- Öffentliche Funktionen ----------

        public static string GetDefaultId(EDataFlow flow)
        {
            var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
            IMMDevice dev = null;
            try
            {
                enumerator.GetDefaultAudioEndpoint(flow, ERole.eConsole, out dev);
                string id;
                dev.GetId(out id);
                return id;
            }
            catch (COMException) { return null; }   // kein Standardgerät vorhanden
            finally { Release(dev); Release(enumerator); }
        }

        public static List<DeviceInfo> List(EDataFlow flow)
        {
            string defId = GetDefaultId(flow);
            var list = new List<DeviceInfo>();
            ForEachDevice(flow, dev =>
            {
                string id;
                dev.GetId(out id);
                list.Add(new DeviceInfo { Id = id, Name = GetName(dev), IsDefault = id == defId });
            });
            return list;
        }

        public static void SetDefault(string id)
        {
            var policy = (IPolicyConfig)new PolicyConfigClient();
            try
            {
                policy.SetDefaultEndpoint(id, ERole.eConsole);
                policy.SetDefaultEndpoint(id, ERole.eMultimedia);
                policy.SetDefaultEndpoint(id, ERole.eCommunications);
            }
            finally { Release(policy); }
        }

        public static int GetVolumePercent(string id)
        {
            float level = 0;
            WithDevice(id, dev => WithVolume(dev, v => v.GetMasterVolumeLevelScalar(out level)));
            return (int)Math.Round(level * 100);
        }

        public static void SetVolumePercent(string id, int percent)
        {
            float level = Math.Max(0, Math.Min(100, percent)) / 100f;
            WithDevice(id, dev => WithVolume(dev, v => v.SetMasterVolumeLevelScalar(level, IntPtr.Zero)));
        }

        // Stummschaltung aller Geräte einer Richtung (Mikrofone oder Wiedergabe)
        public static void GetMuteState(EDataFlow flow, out int total, out int muted)
        {
            int t = 0, m = 0;
            ForEachDevice(flow, dev => WithVolume(dev, v =>
            {
                bool isMuted;
                v.GetMute(out isMuted);
                t++;
                if (isMuted) m++;
            }));
            total = t;
            muted = m;
        }

        public static void SetMuteAll(EDataFlow flow, bool mute)
        {
            ForEachDevice(flow, dev => WithVolume(dev, v => v.SetMute(mute, IntPtr.Zero)));
        }

        // Nimmt gerade irgendein Programm von einem Mikrofon auf?
        public static bool CaptureSessionActive()
        {
            bool active = false;
            uint self = (uint)Process.GetCurrentProcess().Id;
            ForEachDevice(EDataFlow.eCapture, dev =>
            {
                if (active) return;
                object o = null;
                IAudioSessionEnumerator en = null;
                try
                {
                    var iid = typeof(IAudioSessionManager2).GUID;
                    dev.Activate(ref iid, 23 /* CLSCTX_ALL */, IntPtr.Zero, out o);
                    ((IAudioSessionManager2)o).GetSessionEnumerator(out en);
                    int count;
                    en.GetCount(out count);
                    for (int i = 0; i < count && !active; i++)
                    {
                        IAudioSessionControl2 s = null;
                        try
                        {
                            en.GetSession(i, out s);
                            int state; uint pid;
                            s.GetState(out state);
                            s.GetProcessId(out pid);
                            if (state == 1 && pid != self) active = true;
                        }
                        catch (Exception) { }
                        finally { if (s != null) Marshal.ReleaseComObject(s); }
                    }
                }
                catch (Exception) { }
                finally
                {
                    if (en != null) Marshal.ReleaseComObject(en);
                    if (o != null) Marshal.ReleaseComObject(o);
                }
            });
            return active;
        }

        public static void GetMicMuteState(out int total, out int muted) { GetMuteState(EDataFlow.eCapture, out total, out muted); }
        public static void SetMicMuteAll(bool mute) { SetMuteAll(EDataFlow.eCapture, mute); }
    }

    // ======================= Sprachen =======================

    // Texte kommen aus Sprachdateien (lang\*.lang). de und en sind in die EXE eingebaut;
    // Dateien im Ordner "lang" neben der EXE ergänzen oder überschreiben sie.
    // Fehlt ein Text in der gewählten Sprache, wird Englisch verwendet.
    static class L
    {
        public const string Auto = "auto";
        static Dictionary<string, string> current = new Dictionary<string, string>();
        static Dictionary<string, string> fallback = new Dictionary<string, string>();
        public static string Code { get; private set; }

        public static string Setting
        {
            get { return Settings.Get("Language", Auto); }
            set { Settings.Put("Language", value); }
        }

        public static void Init() { Load(Setting); }

        public static void Load(string setting)
        {
            string code = setting == Auto || string.IsNullOrEmpty(setting)
                ? CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.ToLowerInvariant()
                : setting;
            fallback = Read("en");
            current = Read(code);
            if (current.Count == 0) { code = "en"; current = fallback; }
            Code = code;
        }

        public static string T(string key)
        {
            string v;
            if (current.TryGetValue(key, out v)) return v;
            if (fallback.TryGetValue(key, out v)) return v;
            return key;
        }

        public static string T(string key, params object[] args)
        {
            try { return string.Format(T(key), args); }
            catch (FormatException) { return T(key); }
        }

        // Verfügbare Sprachen: Code → Anzeigename
        public static List<KeyValuePair<string, string>> Available()
        {
            var codes = new List<string>();
            foreach (var r in Assembly.GetExecutingAssembly().GetManifestResourceNames())
                if (r.StartsWith("lang.") && r.EndsWith(".lang")) AddCode(codes, r.Substring(5, r.Length - 10));
            try
            {
                if (Directory.Exists(LangDir))
                    foreach (var f in Directory.GetFiles(LangDir, "*.lang"))
                        AddCode(codes, Path.GetFileNameWithoutExtension(f));
            }
            catch (Exception) { }
            var list = codes.ConvertAll(c =>
            {
                string name;
                if (!Read(c).TryGetValue("language.name", out name)) name = c;
                return new KeyValuePair<string, string>(c, name);
            });
            list.Sort((a, b) => string.Compare(a.Value, b.Value, StringComparison.CurrentCultureIgnoreCase));
            return list;
        }

        static void AddCode(List<string> codes, string code)
        {
            code = code.ToLowerInvariant();
            if (!codes.Contains(code)) codes.Add(code);
        }

        static string LangDir
        {
            get { return Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "lang"); }
        }

        static Dictionary<string, string> Read(string code)
        {
            var d = new Dictionary<string, string>();
            try
            {
                using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("lang." + code + ".lang"))
                    if (s != null)
                        using (var reader = new StreamReader(s, Encoding.UTF8)) Parse(reader.ReadToEnd(), d);
            }
            catch (Exception) { }
            try
            {
                string file = Path.Combine(LangDir, code + ".lang");
                if (File.Exists(file)) Parse(File.ReadAllText(file, Encoding.UTF8), d);
            }
            catch (Exception) { }
            return d;
        }

        static void Parse(string text, Dictionary<string, string> d)
        {
            foreach (var raw in text.Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                int i = line.IndexOf('=');
                if (i <= 0) continue;
                d[line.Substring(0, i).Trim()] = line.Substring(i + 1).Trim().Replace("\\n", "\n");
            }
        }
    }

    // ======================= Befehle, Sets & Belegungen =======================

    class Command
    {
        public string Type;      // z. B. "mic.mute"
        public string Arg;       // Geräte-ID, Set-Name oder Prozentwert
        public string ArgName;   // Anzeigename des Geräts

        public Command(string type, string arg, string argName)
        {
            Type = type;
            Arg = arg ?? "";
            ArgName = argName ?? "";
        }

        public Command(string type) : this(type, "", "") { }

        public string Serialize() { return Type + "\t" + Arg + "\t" + ArgName; }

        public static Command Parse(string s)
        {
            if (string.IsNullOrEmpty(s)) return null;
            var p = s.Split('\t');
            if (p[0].Length == 0) return null;
            return new Command(p[0], p.Length > 1 ? p[1] : "", p.Length > 2 ? p[2] : "");
        }

        public Command Clone() { return new Command(Type, Arg, ArgName); }

        public string Label { get { return Commands.Describe(this); } }
    }

    static class Commands
    {
        public const string
            MicToggle = "mic.toggle", MicMute = "mic.mute", MicUnmute = "mic.unmute",
            MicNext = "mic.next", MicUse = "mic.use", MicVolume = "mic.volume",
            SoundToggle = "sound.toggle", SoundMute = "sound.mute", SoundUnmute = "sound.unmute",
            PlaybackNext = "playback.next", PlaybackUse = "playback.use", PlaybackVolume = "playback.volume",
            CamToggle = "cam.toggle", CamOff = "cam.off", CamOn = "cam.on",
            CamNext = "cam.next", CamUse = "cam.use", CamEnableDevices = "cam.enabledevices",
            PrivacyToggle = "privacy.toggle",
            AllToggle = "all.toggle", AllOff = "all.off", AllOn = "all.on",
            SetNext = "set.next", SetRun = "set.run", PanelOpen = "panel.open";

        public static string Describe(Command c)
        {
            switch (c.Type)
            {
                case MicToggle: return L.T("cmd.mic.toggle");
                case MicMute: return L.T("cmd.mic.mute");
                case MicUnmute: return L.T("cmd.mic.unmute");
                case MicNext: return L.T("cmd.mic.next");
                case MicUse: return L.T("cmd.mic.use", DeviceNames.Strip(c.ArgName));
                case MicVolume: return L.T("cmd.mic.volume", c.Arg);
                case SoundToggle: return L.T("cmd.sound.toggle");
                case SoundMute: return L.T("cmd.sound.mute");
                case SoundUnmute: return L.T("cmd.sound.unmute");
                case PlaybackNext: return L.T("cmd.playback.next");
                case PlaybackUse: return L.T("cmd.playback.use", DeviceNames.Strip(c.ArgName));
                case PlaybackVolume: return L.T("cmd.playback.volume", c.Arg);
                case CamToggle: return L.T("cmd.cam.toggle");
                case CamOff: return L.T("cmd.cam.off");
                case CamOn: return L.T("cmd.cam.on");
                case CamNext: return L.T("cmd.cam.next");
                case CamUse: return L.T("cmd.cam.use", DeviceNames.Strip(c.ArgName));
                case CamEnableDevices: return L.T("cmd.cam.enabledevices");
                case PrivacyToggle: return L.T("cmd.privacy.toggle");
                case AllToggle: return L.T("cmd.all.toggle");
                case AllOff: return L.T("cmd.all.off");
                case AllOn: return L.T("cmd.all.on");
                case SetNext: return L.T("cmd.set.next");
                case SetRun: return L.T("cmd.set.run", c.Arg);
                case PanelOpen: return L.T("cmd.panel.open");
                default: return c.Type;
            }
        }

        // Für die zweizeilige Darstellung: Befehl (oben) und Gerät/Wert (unten, kann null sein)
        public static string Title(Command c)
        {
            switch (c.Type)
            {
                case MicUse: return L.T("cmdtitle.mic.use");
                case PlaybackUse: return L.T("cmdtitle.playback.use");
                case CamUse: return L.T("cmdtitle.cam.use");
                case MicVolume: return L.T("cmdtitle.mic.volume");
                case PlaybackVolume: return L.T("cmdtitle.playback.volume");
                case SetRun: return L.T("cmdtitle.set.run");
                default: return Describe(c);
            }
        }

        public static string Detail(Command c)
        {
            switch (c.Type)
            {
                case MicUse:
                case PlaybackUse:
                case CamUse: return DeviceNames.Strip(c.ArgName);   // gespeichert bleibt der volle Name
                case MicVolume:
                case PlaybackVolume: return c.Arg + " %";
                case SetRun: return c.Arg;
                default: return null;
            }
        }

        public static List<Command> ReadList(RegistryKey k, string valueName)
        {
            var list = new List<Command>();
            var raw = k == null ? null : k.GetValue(valueName) as string[];
            if (raw == null) return list;
            foreach (var s in raw)
            {
                var c = Command.Parse(s);
                if (c != null) list.Add(c);
            }
            return list;
        }

        public static void WriteList(RegistryKey k, string valueName, List<Command> cmds)
        {
            k.SetValue(valueName, cmds.ConvertAll(c => c.Serialize()).ToArray(), RegistryValueKind.MultiString);
        }

        public static List<Command> CloneList(List<Command> cmds) { return cmds.ConvertAll(c => c.Clone()); }
    }

    // Belegung von Linksklick, Doppelklick und Tastenkürzel mit Befehlslisten
    static class Bindings
    {
        public const string Key = Settings.Key + @"\Bindings";
        public const string LeftClick = "LeftClick", Hotkey = "Hotkey";

        public static List<Command> Get(string trigger)
        {
            using (var k = Registry.CurrentUser.OpenSubKey(Key))
            {
                if (k == null || k.GetValue(trigger) == null)
                {
                    // Standardbelegung
                    var def = new List<Command>();
                    if (trigger == LeftClick) def.Add(new Command(Commands.PanelOpen));
                    else if (trigger == LeftClick + ".sound") def.Add(new Command(Commands.SoundToggle));
                    else if (trigger == LeftClick + ".cam") def.Add(new Command(Commands.CamToggle));
                    else def.Add(new Command(Commands.MicToggle));
                    return def;
                }
                return Commands.ReadList(k, trigger);
            }
        }

        public static void Set(string trigger, List<Command> cmds)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(Key)) Commands.WriteList(k, trigger, cmds);
        }
    }

    class Profile
    {
        public string Name;
        public List<Command> Commands = new List<Command>();
    }

    // Sets = benannte Befehlslisten
    static class Profiles
    {
        public const string Key = Settings.Key + @"\Profiles";

        public static List<Profile> Load()
        {
            var list = new List<Profile>();
            using (var k = Registry.CurrentUser.OpenSubKey(Key))
            {
                if (k == null) return list;
                foreach (var name in k.GetValueNames())
                    list.Add(new Profile { Name = name, Commands = global::AVTrayController.Commands.ReadList(k, name) });
            }
            // eigene Reihenfolge (im Sets-Fenster mit ↑/↓ festgelegt); Sets ohne Platz darin – z. B. neue – ans Ende, alphabetisch
            var order = Order;
            list.Sort((a, b) =>
            {
                int ia = order.IndexOf(a.Name), ib = order.IndexOf(b.Name);
                if (ia < 0) ia = int.MaxValue;
                if (ib < 0) ib = int.MaxValue;
                return ia != ib ? ia.CompareTo(ib) : string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
            });
            return list;
        }

        static List<string> Order
        {
            get { return Settings.GetList("ProfileOrder"); }
            set { Settings.PutList("ProfileOrder", value); }
        }

        // Neue Reihenfolge übernehmen (z. B. nach Drag & Drop im Panel)
        public static void SetOrder(List<string> names) { Order = new List<string>(names); }

        public static Profile Find(string name)
        {
            return Load().Find(p => string.Equals(p.Name, name, StringComparison.CurrentCultureIgnoreCase));
        }

        public static bool Exists(string name) { return Find(name) != null; }

        public static void Save(Profile p)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(Key)) global::AVTrayController.Commands.WriteList(k, p.Name, p.Commands);
        }

        public static void Delete(string name)
        {
            using (var k = Registry.CurrentUser.OpenSubKey(Key, true))
                if (k != null) k.DeleteValue(name, false);
            if (LastApplied == name) LastApplied = "";
        }

        // Umbenennen inkl. aller Verweise in anderen Sets und Belegungen
        public static void Rename(string oldName, string newName)
        {
            var p = Find(oldName);
            if (p == null) return;
            var order = Order;
            Delete(oldName);
            p.Name = newName;
            Save(p);
            int pos = order.IndexOf(oldName);   // Platz in der Reihenfolge behalten
            if (pos >= 0) { order[pos] = newName; Order = order; }
            foreach (var other in Load())
                if (ReplaceRef(other.Commands, oldName, newName)) Save(other);
            foreach (var t in new[] { Bindings.LeftClick + ".mic", Bindings.LeftClick + ".sound", Bindings.LeftClick + ".cam", Bindings.Hotkey })
            {
                var cmds = Bindings.Get(t);
                if (ReplaceRef(cmds, oldName, newName)) Bindings.Set(t, cmds);
            }
            if (LastApplied == oldName) LastApplied = newName;
        }

        static bool ReplaceRef(List<Command> cmds, string oldName, string newName)
        {
            bool changed = false;
            foreach (var c in cmds)
                if (c.Type == global::AVTrayController.Commands.SetRun && c.Arg == oldName) { c.Arg = newName; changed = true; }
            return changed;
        }

        public static string LastApplied
        {
            get { return Settings.Get("LastProfile", ""); }
            set { Settings.Put("LastProfile", value ?? ""); }
        }
    }

    static class Settings
    {
        public const string Key = @"Software\AVTrayController";

        public static string Get(string name, string def)
        {
            using (var k = Registry.CurrentUser.OpenSubKey(Key))
            {
                var v = k == null ? null : k.GetValue(name) as string;
                return v ?? def;
            }
        }

        public static void Put(string name, string value)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(Key)) k.SetValue(name, value);
        }

        // gespeicherte Werte entfernen – danach gilt wieder die Voreinstellung
        public static void Remove(string subKey, params string[] names)
        {
            using (var k = Registry.CurrentUser.OpenSubKey(subKey, true))
                if (k != null) foreach (var n in names) k.DeleteValue(n, false);
        }

        public static List<string> GetList(string name)
        {
            using (var k = Registry.CurrentUser.OpenSubKey(Key))
            {
                var v = k == null ? null : k.GetValue(name) as string[];
                return v == null ? new List<string>() : new List<string>(v);
            }
        }

        public static void PutList(string name, List<string> values)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(Key)) k.SetValue(name, values.ToArray(), RegistryValueKind.MultiString);
        }

        public static bool ShowOverlay
        {
            get { return Get("ShowOverlay", "1") == "1"; }
            set { Put("ShowOverlay", value ? "1" : "0"); }
        }

        // Statusmeldung: Position (t/b = oben/unten, l/c/r = links/Mitte/rechts), Größe (s/m/l),
        // ausführlich (bei Sets jeden Schritt zeigen), Anzeigedauer in ms (0,5–10 s in 0,5-s-Schritten)
        public static readonly string[] OverlayPositions = { "tl", "tc", "tr", "ml", "mc", "mr", "bl", "bc", "br" };   // 3×3, zeilenweise
        public static readonly string[] OverlaySizes = { "xs", "s", "m", "l" };   // xs = sehr klein (wie W2D, Andi 27.12.2026)

        public static string OverlayPosition
        {
            get { string v = Get("OverlayPosition", "tc"); return Array.IndexOf(OverlayPositions, v) >= 0 ? v : "tc"; }   // Standard oben Mitte (Andi, 23.12.2026)
            set { Put("OverlayPosition", value); }
        }

        public static string OverlaySize
        {
            get { string v = Get("OverlaySize", "s"); return Array.IndexOf(OverlaySizes, v) >= 0 ? v : "s"; }
            set { Put("OverlaySize", value); }
        }

        // Kameras über AV Tray steuern (braucht Admin-Rechte). Beim ersten Start: an, wenn der Benutzer
        // Admin-Rechte bekommen kann (Administrator mit oder ohne UAC), sonst aus – dann gibt es keine Abfrage,
        // die er nicht bestätigen könnte.
        public static bool CameraControl
        {
            get
            {
                string v = Get("CameraControl", null);
                if (v == null)
                {
                    bool d = Elevation.CanElevate;
                    Put("CameraControl", d ? "1" : "0");
                    return d;
                }
                return v == "1";
            }
            set { Put("CameraControl", value ? "1" : "0"); }
        }

        // Ton beim Ändern der Wiedergabe-Lautstärke im Panel: aus / Windows-Signalton / eigener kurzer "Plopp"
        public const string VolumeSoundOff = "off", VolumeSoundWindows = "windows", VolumeSoundPop = "pop";
        public static readonly string[] VolumeSounds = { VolumeSoundOff, VolumeSoundWindows, VolumeSoundPop };

        public static string VolumeSound
        {
            get { string v = Get("VolumeSound", VolumeSoundWindows); return Array.IndexOf(VolumeSounds, v) >= 0 ? v : VolumeSoundWindows; }
            set { Put("VolumeSound", value); }
        }

        // Geräteauswahl je Ansicht: true = als Liste (ein Klick), false = zum Aufklappen (Auswahlfeld / Untermenü).
        // Vorgabe: der frühere gemeinsame Wert "DeviceLists"
        public static bool DeviceListsPanel
        {
            get { return Get("DeviceListsPanel", Get("DeviceLists", "1")) == "1"; }
            set { Put("DeviceListsPanel", value ? "1" : "0"); }
        }

        public static bool DeviceListsMenu
        {
            get { return Get("DeviceListsMenu", Get("DeviceLists", "1")) == "1"; }
            set { Put("DeviceListsMenu", value ? "1" : "0"); }
        }

        // Farben der Statusmeldungen: "accent" = Windows-Akzentfarbe, "icon" = Farbe der Tray-Symbole, "traffic" = Ampel
        public static readonly string[] OverlayColorModes = { "accent", "icon", "traffic" };

        public static string OverlayColors
        {
            get { string v = Get("OverlayColors", "accent"); return Array.IndexOf(OverlayColorModes, v) >= 0 ? v : "accent"; }   // Standard Akzentfarbe (Andi, 23.12.2026)
            set { Put("OverlayColors", value); }
        }

        // Aufmerksamkeits-Effekt der Statusmeldungen: "none", "ring" (Leuchtring um die Karte), "pulse2" (Feld pulsiert
        // zweimal), "shakepulse" (Kopfschütteln + Puls), "twist" (Dreh-Schütteln), "wiggle" (Symbol pendelt) – Andi 23.12.2026;
        // weitere Effekte hier ergänzen (+ Overlay.Animate, lang-Keys settings.overlay.effect.<name>)
        public static readonly string[] OverlayEffects = { "none", "ring", "pulse2", "shakepulse", "twist", "wiggle" };
        public static string OverlayEffect
        {
            get { string v = Get("OverlayEffect", "ring"); return Array.IndexOf(OverlayEffects, v) >= 0 ? v : "ring"; }
            set { Put("OverlayEffect", value); }
        }

        // wofür: "warn" = Hinweise (orange) und Gerätezugriff ("wird benutzt"), "all" = alle Meldungen
        public static readonly string[] OverlayEffectScopes = { "warn", "all" };
        public static string OverlayEffectScope
        {
            get { string v = Get("OverlayEffectScope", "warn"); return Array.IndexOf(OverlayEffectScopes, v) >= 0 ? v : "warn"; }
            set { Put("OverlayEffectScope", value); }
        }

        public static bool OverlayDetails
        {
            get { return Get("OverlayDetails", "0") == "1"; }
            set { Put("OverlayDetails", value ? "1" : "0"); }
        }

        public static int OverlayDuration
        {
            get
            {
                int v;
                if (!int.TryParse(Get("OverlayDuration", "3000"), out v)) v = 3000;   // Standard 3 s (Andi, 23.12.2026)
                return Math.Max(500, Math.Min(10000, v / 500 * 500));
            }
            set { Put("OverlayDuration", value.ToString(CultureInfo.InvariantCulture)); }
        }
    }

    // Übernahme der Daten aus älteren Versionen (MicMute, AVC, einfache Sets/Aktionen)
    static class Migration
    {
        public static void Run()
        {
            try { FromOlderVersions(); } catch (Exception) { }
            try { OldSetsToProfiles(); } catch (Exception) { }
            try { OldActionsToBindings(); } catch (Exception) { }
            try { LeftClickToMicIcon(); } catch (Exception) { }
            try { RemoveDoubleClick(); } catch (Exception) { }
            try { RemoveIconStyle(); } catch (Exception) { }
        }

        // Einstellungen aus "AVC" bzw. "MicMute" übernehmen und alte Autostart-Einträge entfernen
        static void FromOlderVersions()
        {
            using (var current = Registry.CurrentUser.OpenSubKey(Settings.Key))
            {
                if (current == null)
                {
                    foreach (var oldPath in new[] { @"Software\AVC", @"Software\MicMute" })
                    {
                        using (var old = Registry.CurrentUser.OpenSubKey(oldPath))
                        {
                            if (old == null) continue;
                            CopyKey(old, Registry.CurrentUser.CreateSubKey(Settings.Key));
                            break;
                        }
                    }
                }
            }
            using (var run = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
            {
                if (run == null) return;
                run.DeleteValue("MicMute", false);
                run.DeleteValue("AVC", false);
            }
        }

        static void CopyKey(RegistryKey src, RegistryKey dst)
        {
            using (dst)
            {
                foreach (var n in src.GetValueNames()) dst.SetValue(n, src.GetValue(n), src.GetValueKind(n));
                foreach (var sub in src.GetSubKeyNames())
                    using (var s = src.OpenSubKey(sub)) CopyKey(s, dst.CreateSubKey(sub));
            }
        }

        static void OldSetsToProfiles()
        {
            using (var check = Registry.CurrentUser.OpenSubKey(Profiles.Key)) if (check != null) return;
            using (var old = Registry.CurrentUser.OpenSubKey(Settings.Key + @"\Sets"))
            {
                if (old == null) return;
                foreach (var name in old.GetValueNames())
                {
                    var v = old.GetValue(name) as string[];
                    if (v == null || v.Length < 4) continue;
                    var p = new Profile { Name = name };
                    if (v[0] != "") p.Commands.Add(new Command(Commands.PlaybackUse, v[0], v[1]));
                    if (v[2] != "") p.Commands.Add(new Command(Commands.MicUse, v[2], v[3]));
                    Profiles.Save(p);
                }
            }
        }

        // Doppelklick-Belegung gibt es nicht mehr (Linksklick musste ihretwegen warten) – gespeicherten Wert entfernen
        static void RemoveDoubleClick()
        {
            using (var k = Registry.CurrentUser.OpenSubKey(Bindings.Key, true))
                if (k != null) k.DeleteValue("DoubleClick", false);
        }

        // Symbolstile (farbig / Warnfarbe) gibt es nicht mehr – es bleibt der Windows-Stil
        static void RemoveIconStyle()
        {
            using (var k = Registry.CurrentUser.OpenSubKey(Settings.Key, true))
                if (k != null) k.DeleteValue("IconStyle", false);
        }

        static void OldActionsToBindings()
        {
            using (var check = Registry.CurrentUser.OpenSubKey(Bindings.Key)) if (check != null) return;
            foreach (var t in new[] { Bindings.LeftClick, Bindings.Hotkey })
            {
                string old = Settings.Get(t, null);
                if (old == null) continue;
                var cmds = new List<Command>();
                var c = MapOld(old);
                if (c != null) cmds.Add(c);
                Bindings.Set(t, cmds);
            }
        }

        // Der alte gemeinsame Linksklick wurde anfangs aufs Mikrofon-Symbol übertragen.
        // Einheitlich ist: jedes Symbol schaltet sein eigenes Gerät – daher einmalig zurücksetzen.
        static void LeftClickToMicIcon()
        {
            if (Settings.Get("IconClicksUnified", "0") == "1") return;
            using (var k = Registry.CurrentUser.OpenSubKey(Bindings.Key, true))
                if (k != null) k.DeleteValue(Bindings.LeftClick + ".mic", false);
            Settings.Put("IconClicksUnified", "1");
        }

        static Command MapOld(string id)
        {
            if (id.StartsWith("set:")) return new Command(Commands.SetRun, id.Substring(4), "");
            switch (id)
            {
                case "mic": return new Command(Commands.MicToggle);
                case "sound": return new Command(Commands.SoundToggle);
                case "cam": return new Command(Commands.CamToggle);
                case "privacy": return new Command(Commands.PrivacyToggle);
                case "nextset": return new Command(Commands.SetNext);
                case "nextplayback": return new Command(Commands.PlaybackNext);
                case "nextmic": return new Command(Commands.MicNext);
                case "nextcamera": return new Command(Commands.CamNext);
                case "panel": return new Command(Commands.PanelOpen);
                default: return null;
            }
        }
    }

    // ======================= Modernes UI (Hell/Dunkel) =======================

    // Bildschirmskalierung (z. B. 150 %): Das Programm meldet sich bei Windows als DPI-fähig,
    // damit Schrift scharf bleibt. Fenster werden in 96-DPI-Einheiten aufgebaut und dann hochskaliert,
    // selbst gezeichnete Elemente rechnen ihre Maße mit Dpi.F um.
    static class Dpi
    {
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

        public static float F = 1f;

        public static void Init()
        {
            try { SetProcessDPIAware(); } catch (Exception) { }
            try { using (var g = Graphics.FromHwnd(IntPtr.Zero)) F = g.DpiX / 96f; } catch (Exception) { F = 1f; }
        }

        public static int S(int v) { return (int)Math.Round(v * F); }
        public static float S(float v) { return v * F; }
        // gemessene Bildschirm-Pixel zurück in 96-DPI-Einheiten
        public static int Logical(int px) { return (int)Math.Ceiling(px / F); }
    }

    static class Palette
    {
        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        public static bool Dark = Theme.IsDark;
        static Color accent = ReadAccent();
        // Abstufungen der Akzentfarbe, wie Windows sie selbst benutzt (Hell 3…1, Basis, Dunkel 1…3); null = nicht lesbar
        static Color[] accentPalette = ReadAccentPalette();

        public static void Refresh()
        {
            Dark = Theme.IsDark;
            ModernRenderer.Dark = Dark;
            accent = ReadAccent();
            accentPalette = ReadAccentPalette();
        }

        // HKCU\...\Explorer\Accent\AccentPalette: 8 Farben à 4 Byte (R, G, B, A)
        static Color[] ReadAccentPalette()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent"))
                {
                    var b = k == null ? null : k.GetValue("AccentPalette") as byte[];
                    if (b == null || b.Length < 28) return null;
                    var cols = new Color[7];
                    for (int i = 0; i < 7; i++) cols[i] = Color.FromArgb(b[i * 4], b[i * 4 + 1], b[i * 4 + 2]);
                    return cols;
                }
            }
            catch (Exception) { return null; }
        }

        // Windows 11 (WinUI): Akzentflächen im dunklen Modus "Hell 2", im hellen Modus "Dunkel 1" – so sehen
        // Buttons, Schalter und Markierungen in Windows aus. Ohne Palette: Näherung über Mischen
        static Color AccentShade(bool dark)
        {
            if (accentPalette != null) return dark ? accentPalette[1] : accentPalette[4];
            return dark ? Mix(accent, Color.White, 0.45f) : accent;
        }

        // Basis-Akzentfarbe (wie in den Windows-Einstellungen gewählt) – für Flächen mit weißem Symbol darauf
        public static Color AccentBase { get { return accent; } }

        static Color C(int r, int g, int b) { return Color.FromArgb(r, g, b); }

        public static Color Window { get { return Dark ? C(32, 32, 32) : C(243, 243, 243); } }
        public static Color Surface { get { return Dark ? C(45, 45, 45) : C(251, 251, 251); } }
        public static Color SurfaceHover { get { return Dark ? C(53, 53, 53) : C(246, 246, 246); } }
        public static Color SurfacePressed { get { return Dark ? C(40, 40, 40) : C(240, 240, 240); } }
        public static Color Border { get { return Dark ? C(62, 62, 62) : C(222, 222, 222); } }
        public static Color BorderStrong { get { return Dark ? C(150, 150, 150) : C(135, 135, 135); } }
        public static Color Fore { get { return Dark ? C(242, 242, 242) : C(27, 27, 27); } }
        public static Color ForeDim { get { return Dark ? C(170, 170, 170) : C(100, 100, 100); } }
        public static Color Disabled { get { return Dark ? C(100, 100, 100) : C(170, 170, 170); } }
        public static Color Thumb { get { return Dark ? C(69, 69, 69) : C(255, 255, 255); } }
        public static Color Accent { get { return AccentShade(Dark); } }
        // Akzentfarbe für einen bestimmten Hintergrund (z. B. Taskleiste hell/dunkel unabhängig von der App)
        public static Color AccentFor(bool dark) { return AccentShade(dark); }
        public static Color AccentHover { get { return Dark ? Mix(Accent, Color.Black, 0.10f) : Mix(Accent, Color.White, 0.10f); } }
        public static Color AccentPressed { get { return Dark ? Mix(Accent, Color.Black, 0.20f) : Mix(Accent, Color.White, 0.20f); } }
        public static Color OnAccent { get { return Dark ? C(0, 0, 0) : C(255, 255, 255); } }

        public static Color Mix(Color a, Color b, float t)
        {
            return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }

        // Windows-Akzentfarbe (gespeichert als 0xAABBGGRR)
        static Color ReadAccent()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\DWM"))
                {
                    object v = k == null ? null : k.GetValue("AccentColor");
                    if (v is int)
                    {
                        int x = (int)v;
                        return Color.FromArgb(x & 0xFF, (x >> 8) & 0xFF, (x >> 16) & 0xFF);
                    }
                }
            }
            catch (Exception) { }
            return C(0, 103, 192);
        }

        public static void SetDarkTitleBar(IntPtr hwnd, bool dark)
        {
            try
            {
                int v = dark ? 1 : 0;
                DwmSetWindowAttribute(hwnd, 20 /* DWMWA_USE_IMMERSIVE_DARK_MODE */, ref v, sizeof(int));
            }
            catch (Exception) { }
        }

        public static GraphicsPath Round(RectangleF r, float radius)
        {
            var path = new GraphicsPath();
            float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            path.AddArc(r.Left, r.Top, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Top, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static void PrepareBackground(Control c, Graphics g)
        {
            g.Clear(c.Parent != null ? c.Parent.BackColor : Window);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            // Koordinate n = Pixelkante: Rahmen auf x,5 (Rechteck 0,5 … Breite-0,5) werden scharfe 1-px-Linien.
            // Ohne das waren Rahmen oben/links 2 px weich und unten/rechts scharf.
            g.PixelOffsetMode = PixelOffsetMode.Half;
        }
    }

    // Basisfenster: Segoe UI, dunkle/helle Titelleiste, folgt Moduswechseln live
    class ModernForm : Form
    {
        public ModernForm()
        {
            Font = new Font("Segoe UI", 9.75f);
            AutoScaleMode = AutoScaleMode.None;   // Skalierung übernimmt OnLoad
            ShowInTaskbar = false;
            TopMost = true;
            KeyPreview = true;
            DoubleBuffered = true;
            SystemEvents.UserPreferenceChanged += OnPreferenceChanged;
            FormClosed += (s, e) => SystemEvents.UserPreferenceChanged -= OnPreferenceChanged;
            // Programmsymbol in der Titelleiste: ohne Symbol (FixedDialog) klebte der Titel direkt am linken Rand
            Icon = TitleIcon;
        }

        static Icon titleIcon;
        static Icon TitleIcon
        {
            get
            {
                if (titleIcon == null)
                    try
                    {
                        using (var bmp = AboutForm.LoadLogo(Dpi.S(16)))
                            titleIcon = Icon.FromHandle(IconRenderer.CreateAlphaIcon(bmp));
                    }
                    catch (Exception) { }
                return titleIcon;
            }
        }

        void OnPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            if (e.Category != UserPreferenceCategory.General) return;
            if (InvokeRequired) { BeginInvoke((Action)(() => { Palette.Refresh(); ApplyTheme(); })); return; }
            Palette.Refresh();
            ApplyTheme();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Palette.Refresh();
            ApplyTheme();
        }

        bool scaled;

        // false: das Fenster ordnet sich selbst in Bildschirm-Pixeln an
        protected virtual bool ScaleOnLoad { get { return true; } }

        protected override void OnLoad(EventArgs e)
        {
            if (!scaled && ScaleOnLoad && Math.Abs(Dpi.F - 1f) > 0.01f) Scale(new SizeF(Dpi.F, Dpi.F));
            scaled = true;
            PositionWindow();
            base.OnLoad(e);
        }

        // Position nach dem Skalieren setzen (Standard: Bildschirmmitte)
        public virtual void PositionWindow()
        {
            if (!scaled) return;
            if (StartPosition == FormStartPosition.CenterParent && Owner != null) CenterToParent();
            else if (StartPosition != FormStartPosition.Manual) CenterToScreen();
        }

        public void ApplyTheme()
        {
            Palette.SetDarkTitleBar(Handle, Palette.Dark);
            BackColor = Palette.Window;
            ApplyTo(Controls);
            Invalidate(true);
        }

        static void ApplyTo(Control.ControlCollection controls)
        {
            foreach (Control c in controls)
            {
                if (c is CommandListEditor) { ((CommandListEditor)c).ApplyTheme(); continue; }
                if (c is Label)
                {
                    ((Label)c).UseMnemonic = false;   // "&" anzeigen statt als Tastenkürzel deuten
                    c.ForeColor = "dim".Equals(c.Tag) ? Palette.ForeDim : "disabled".Equals(c.Tag) ? Palette.Disabled : Palette.Fore;
                    c.BackColor = Palette.Window;
                }
                else if (c is TextBox) { c.ForeColor = Palette.Fore; c.BackColor = Palette.Surface; }
                if (c.HasChildren) ApplyTo(c.Controls);
                c.Invalidate();
            }
        }
    }

    // Basis für selbst gezeichnete Bedienelemente
    class ModernControl : Control
    {
        protected bool hover;

        public ModernControl()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            TabStop = true;
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

        // Popup wurde durch einen Klick auf dieses Element (bzw. den Bereich, der es geöffnet hat) geschlossen:
        // der folgende Mausklick darf es nicht gleich wieder öffnen (gewohnt: nochmal draufklicken = zuklappen)
        int closedByClickAt;

        protected void NotePopupClosed(ToolStripDropDownClosedEventArgs e, Rectangle area)
        {
            closedByClickAt = e.CloseReason == ToolStripDropDownCloseReason.AppClicked && area.Contains(PointToClient(Cursor.Position))
                ? Environment.TickCount | 1 : 0;
        }

        // im MouseDown abfragen; gilt nur für den Klick direkt nach dem Schließen
        protected bool PopupJustClosedByClick()
        {
            bool r = closedByClickAt != 0 && unchecked(Environment.TickCount - closedByClickAt) < 400;
            closedByClickAt = 0;
            return r;
        }
    }

    class ModernButton : ModernControl, IButtonControl
    {
        bool pressed;
        public bool Primary { get; set; }
        public DialogResult DialogResult { get; set; }

        public ModernButton() { Size = new Size(98, 32); }

        public void NotifyDefault(bool value) { }
        public void PerformClick() { if (Enabled) OnClick(EventArgs.Empty); }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            var f = FindForm();
            if (f != null && DialogResult != DialogResult.None) f.DialogResult = DialogResult;
        }

        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { pressed = true; Focus(); Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { pressed = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnKeyUp(KeyEventArgs e) { if (e.KeyCode == Keys.Space) PerformClick(); base.OnKeyUp(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Palette.PrepareBackground(this, g);
            var r = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
            Color fill, border, text;
            if (!Enabled) { fill = Palette.Surface; border = Palette.Border; text = Palette.Disabled; }
            else if (Primary)
            {
                fill = pressed ? Palette.AccentPressed : hover ? Palette.AccentHover : Palette.Accent;
                border = fill;
                text = Palette.OnAccent;
            }
            else
            {
                fill = pressed ? Palette.SurfacePressed : hover ? Palette.SurfaceHover : Palette.Surface;
                border = Palette.Border;
                text = Palette.Fore;
            }
            using (var p = Palette.Round(r, Dpi.S(5f)))
            {
                using (var b = new SolidBrush(fill)) g.FillPath(b, p);
                using (var pen = new Pen(border)) g.DrawPath(pen, p);
            }
            if (Focused && ShowFocusCues)
                using (var p = Palette.Round(new RectangleF(Dpi.S(2.5f), Dpi.S(2.5f), Width - Dpi.S(5f), Height - Dpi.S(5f)), Dpi.S(3f)))
                using (var pen = new Pen(Color.FromArgb(150, text), 1f)) g.DrawPath(pen, p);
            TextRenderer.DrawText(g, Text, Font, ClientRectangle, text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    // Auswahlfeld, dessen Liste als (ebenfalls modernes) Menü aufklappt
    class ModernDropDown : ModernControl
    {
        readonly List<string> items = new List<string>();
        int selected = -1;
        public event EventHandler SelectedIndexChanged;
        // derselbe Eintrag wurde erneut gewählt (z. B. "Eigene Farbe…" nochmal, um die Farbe zu ändern)
        public event EventHandler Reselected;
        public bool DroppedDown { get; private set; }
        // optional: Farbfelder vor dem Text je Eintrag (z. B. Farben der Statusmeldungen)
        public Func<int, Color[]> Swatches;

        public ModernDropDown() { Size = new Size(328, 32); }

        // kleine Farbfelder (Quadrate mit runden Ecken, wie die Farbfelder bei "Farbe") rechtsbündig bis "right";
        // Rückgabe: belegte Breite in Pixeln inkl. Abstand nach links
        public static int DrawSwatches(Graphics g, Color[] cols, float right, float cy)
        {
            if (cols == null || cols.Length == 0) return 0;
            float u = Dpi.F, d = (float)Math.Round(14 * u), gap = (float)Math.Round(4 * u);
            float top = (float)Math.Round(cy - d / 2f);
            var old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            for (int i = 0; i < cols.Length; i++)
            {
                float x = (float)Math.Round(right - (cols.Length - i) * d - (cols.Length - 1 - i) * gap);
                using (var p = Palette.Round(new RectangleF(x, top, d, d), 3 * u))
                using (var b = new SolidBrush(cols[i])) g.FillPath(b, p);
                using (var p = Palette.Round(new RectangleF(x + 0.5f, top + 0.5f, d - 1, d - 1), 3 * u))
                using (var pen = new Pen(Color.FromArgb(Palette.Dark ? 50 : 35, Palette.Dark ? Color.White : Color.Black))) g.DrawPath(pen, p);
            }
            g.SmoothingMode = old;
            return (int)Math.Ceiling(cols.Length * d + (cols.Length - 1) * gap + 8 * u);
        }

        public int SelectedIndex
        {
            get { return selected; }
            set
            {
                if (value == selected || value < -1 || value >= items.Count) return;
                selected = value;
                Invalidate();
                if (SelectedIndexChanged != null) SelectedIndexChanged(this, EventArgs.Empty);
            }
        }

        public int Count { get { return items.Count; } }

        // Einträge setzen, ohne SelectedIndexChanged auszulösen
        public void SetItems(IEnumerable<string> list, int index)
        {
            items.Clear();
            items.AddRange(list);
            selected = index;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) { Focus(); if (!PopupJustClosedByClick()) ShowList(); }
            base.OnMouseDown(e);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            return keyData == Keys.Up || keyData == Keys.Down || base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Down && e.Alt || e.KeyCode == Keys.F4 || e.KeyCode == Keys.Space) ShowList();
            else if (e.KeyCode == Keys.Down && selected < items.Count - 1) SelectedIndex = selected + 1;
            else if (e.KeyCode == Keys.Up && selected > 0) SelectedIndex = selected - 1;
            base.OnKeyDown(e);
        }

        void ShowList()
        {
            if (!Enabled || items.Count == 0 || DroppedDown) return;
            var list = new ChoiceList(items, selected, Width) { Swatches = Swatches };
            var host = new ToolStripControlHost(list) { Margin = Padding.Empty, Padding = Padding.Empty, AutoSize = false, Size = list.Size };
            var popup = new ToolStripDropDown { Padding = Padding.Empty, DropShadowEnabled = true };
            popup.Items.Add(host);
            popup.HandleCreated += (s, e) => Theme.RoundCorners(popup.Handle);
            list.Chosen += i =>
            {
                popup.Close();
                if (i == selected) { if (Reselected != null) Reselected(this, EventArgs.Empty); }
                else SelectedIndex = i;
            };
            popup.Closed += (s, e) =>
            {
                NotePopupClosed(e, ClientRectangle);
                DroppedDown = false;
                Invalidate();
                BeginInvoke((Action)(() => popup.Dispose()));
            };
            DroppedDown = true;
            Invalidate();
            popup.Show(this, new Point(0, Height + Dpi.S(2)));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Palette.PrepareBackground(this, g);
            var r = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
            Color fill = !Enabled ? Palette.Surface : DroppedDown ? Palette.SurfacePressed : hover ? Palette.SurfaceHover : Palette.Surface;
            using (var p = Palette.Round(r, Dpi.S(5f)))
            {
                using (var b = new SolidBrush(fill)) g.FillPath(b, p);
                using (var pen = new Pen(Focused || DroppedDown ? Palette.Accent : Palette.Border)) g.DrawPath(pen, p);
            }
            string text = selected >= 0 && selected < items.Count ? items[selected] : "";
            Color fore = Enabled ? Palette.Fore : Palette.Disabled;
            // Farbfelder rechts, vor dem Pfeil
            int sw = Swatches != null && selected >= 0 ? DrawSwatches(g, Swatches(selected), Width - Dpi.S(34), Height / 2f) : 0;
            TextRenderer.DrawText(g, text, Font, new Rectangle(Dpi.S(11), 0, Width - Dpi.S(44) - sw, Height), fore,
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            // Pfeil
            float u = Dpi.F, cx = Width - 18 * u, cy = Height / 2f;
            using (var pen = new Pen(Enabled ? Palette.ForeDim : Palette.Disabled, 1.4f * u))
                g.DrawLines(pen, new[] { new PointF(cx - 4.5f * u, cy - 2 * u), new PointF(cx, cy + 2.5f * u), new PointF(cx + 4.5f * u, cy - 2 * u) });
        }
    }

    // Selbst gezeichnete Auswahlliste für das Popup eines ModernDropDown
    class ChoiceList : Control
    {
        readonly List<string> items;
        int selected, hot = -1, offset;
        readonly int itemH, pad, visible;
        public event Action<int> Chosen;

        public Func<int, Color[]> Swatches;

        public ChoiceList(List<string> items, int selected, int width)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            this.items = new List<string>(items);
            this.selected = selected;
            itemH = Dpi.S(34);
            pad = Dpi.S(4);
            visible = Math.Min(items.Count, 10);
            Font = Theme.MenuFont;
            Size = new Size(width, visible * itemH + 2 * pad);
            if (selected >= visible) offset = Math.Min(selected - visible + 1, items.Count - visible);
        }

        int IndexAt(int y) { int i = (y - pad) / itemH + offset; return y >= pad && i >= 0 && i < items.Count ? i : -1; }

        protected override void OnMouseMove(MouseEventArgs e) { int i = IndexAt(e.Y); if (i != hot) { hot = i; Invalidate(); } base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { hot = -1; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseClick(MouseEventArgs e) { int i = IndexAt(e.Y); if (i >= 0 && Chosen != null) Chosen(i); base.OnMouseClick(e); }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            offset = Math.Max(0, Math.Min(items.Count - visible, offset - Math.Sign(e.Delta)));
            Invalidate();
            base.OnMouseWheel(e);
        }

        protected override bool IsInputKey(Keys k) { return k == Keys.Up || k == Keys.Down || k == Keys.Enter || base.IsInputKey(k); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            int cur = hot >= 0 ? hot : selected;
            if (e.KeyCode == Keys.Down) hot = Math.Min(items.Count - 1, cur + 1);
            else if (e.KeyCode == Keys.Up) hot = Math.Max(0, cur - 1);
            else if (e.KeyCode == Keys.Enter && cur >= 0 && Chosen != null) { Chosen(cur); return; }
            if (hot >= 0)
            {
                if (hot < offset) offset = hot;
                if (hot >= offset + visible) offset = hot - visible + 1;
            }
            Invalidate();
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color back = Palette.Dark ? Color.FromArgb(44, 44, 44) : Color.FromArgb(249, 249, 249);
            Color hover = Palette.Dark ? Color.FromArgb(62, 62, 62) : Color.FromArgb(232, 232, 232);
            g.Clear(back);
            float u = Dpi.F;
            for (int v = 0; v < visible; v++)
            {
                int i = v + offset;
                var r = new Rectangle(pad, pad + v * itemH, Width - 2 * pad, itemH);
                if (i == selected || i == hot)
                {
                    using (var path = Palette.Round(new RectangleF(r.X, r.Y + u, r.Width, r.Height - 2 * u), 4 * u))
                    using (var b = new SolidBrush(hover)) g.FillPath(b, path);
                }
                if (i == selected)
                {
                    float h = 16 * u;
                    using (var path = Palette.Round(new RectangleF(r.X + 5 * u, r.Y + (r.Height - h) / 2, 3 * u, h), 1.5f * u))
                    using (var b = new SolidBrush(Palette.Accent)) g.FillPath(b, path);
                }
                // Text mit Abstand zum Akzentstrich, davor ggf. Farbfelder
                int sw = Swatches != null ? ModernDropDown.DrawSwatches(g, Swatches(i), r.Right - Dpi.S(10), r.Y + r.Height / 2f) : 0;
                TextRenderer.DrawText(g, items[i], Font, new Rectangle(Dpi.S(16), r.Y, Width - Dpi.S(28) - sw, r.Height),
                    Palette.Fore, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
        }
    }

    // Farbauswahl: zwei Zeilen mit Farbfeld und Beschriftung – "Windows-Akzentfarbe" und "Eigene Farbe".
    // Klick auf "Eigene Farbe" öffnet immer das Farbraster (darunter "Weitere Farben…" = Windows-Farbdialog).
    class ColorSwatches : ModernControl
    {
        const int AccentRow = 0, CustomRow = 1;
        string chosen = TrayIcons.ColorAccent, custom;
        int hot = -1, focusRow;
        public event EventHandler ValueChanged;

        public ColorSwatches() { Size = new Size(256, 68); Cursor = Cursors.Hand; }

        // gespeicherter Wert: "accent" oder #RRGGBB
        public string Value
        {
            get { return chosen; }
            set
            {
                chosen = Parse(value) != Color.Empty ? value : TrayIcons.ColorAccent;
                if (chosen != TrayIcons.ColorAccent) custom = chosen;
                focusRow = SelectedRow;
                Invalidate();
            }
        }

        // zuletzt gewählte eigene Farbe (bleibt im Feld, auch wenn die Akzentfarbe gewählt ist)
        public string Custom { get { return custom; } set { custom = Parse(value) != Color.Empty ? value : null; Invalidate(); } }

        int SelectedRow { get { return chosen == TrayIcons.ColorAccent ? AccentRow : CustomRow; } }

        static Color Parse(string v)
        {
            if (v == null || v.Length != 7 || v[0] != '#') return Color.Empty;
            try { return ColorTranslator.FromHtml(v); } catch (Exception) { return Color.Empty; }
        }

        public static string Hex(Color c) { return "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2"); }

        int Gap { get { return Dpi.S(4); } }
        int RowH { get { return (Height - Gap) / 2; } }
        int Tile { get { return Dpi.S(28); } }

        Rectangle RowRect(int i) { return new Rectangle(0, i * (RowH + Gap), Width, RowH); }
        Rectangle TileRect(int i) { var r = RowRect(i); return new Rectangle(0, r.Y + (r.Height - Tile) / 2, Tile, Tile); }

        int RowAt(Point p) { for (int i = 0; i < 2; i++) if (RowRect(i).Contains(p)) return i; return -1; }

        void SetValue(string v)
        {
            chosen = v;
            Invalidate();
            if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
        }

        void Choose(int row)
        {
            if (!Enabled || row < 0) return;
            focusRow = row;
            if (row == AccentRow) { if (chosen != TrayIcons.ColorAccent) SetValue(TrayIcons.ColorAccent); }
            else ShowPicker();
        }

        void ShowPicker()
        {
            var grid = new ColorGrid(Parse(custom));
            var host = new ToolStripControlHost(grid) { Margin = Padding.Empty, Padding = Padding.Empty, AutoSize = false, Size = grid.Size };
            var popup = new ToolStripDropDown { Padding = Padding.Empty, DropShadowEnabled = true };
            popup.Items.Add(host);
            popup.HandleCreated += (s, e) => Theme.RoundCorners(popup.Handle);
            grid.Chosen += c => { popup.Close(); custom = Hex(c); SetValue(custom); };
            grid.More += () =>
            {
                popup.Close();
                Color start = Parse(custom) != Color.Empty ? Parse(custom) : TrayIcons.IconColor;
                using (var dlg = new ColorDialog { FullOpen = true, AnyColor = true, Color = start })
                    if (dlg.ShowDialog(FindForm()) == DialogResult.OK) { custom = Hex(dlg.Color); SetValue(custom); }
            };
            popup.Closed += (s, e) => { NotePopupClosed(e, RowRect(CustomRow)); BeginInvoke((Action)(() => popup.Dispose())); };
            popup.Show(this, new Point(0, RowRect(CustomRow).Bottom + Dpi.S(4)));
            grid.Focus();
        }

        protected override void OnMouseMove(MouseEventArgs e) { int i = RowAt(e.Location); if (i != hot) { hot = i; Invalidate(); } base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { hot = -1; base.OnMouseLeave(e); }

        // Klick auf "Eigene Farbe" bei offenem Farbraster: nur zuklappen
        bool skipClick;
        protected override void OnMouseDown(MouseEventArgs e) { skipClick = PopupJustClosedByClick(); base.OnMouseDown(e); }
        protected override void OnMouseClick(MouseEventArgs e) { if (e.Button == MouseButtons.Left && !skipClick) { Focus(); Choose(RowAt(e.Location)); } base.OnMouseClick(e); }

        protected override bool IsInputKey(Keys k) { return k == Keys.Up || k == Keys.Down || base.IsInputKey(k); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Up && focusRow > 0) { focusRow = 0; Invalidate(); }
            else if (e.KeyCode == Keys.Down && focusRow < 1) { focusRow = 1; Invalidate(); }
            else if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) { Choose(focusRow); e.Handled = true; }
            base.OnKeyDown(e);
        }

        protected override void OnGotFocus(EventArgs e) { focusRow = SelectedRow; base.OnGotFocus(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Palette.PrepareBackground(this, g);
            float u = Dpi.F;
            int inset = Dpi.S(4), sel = SelectedRow;
            for (int i = 0; i < 2; i++)
            {
                var r = TileRect(i);
                var inner = new Rectangle(r.X + inset, r.Y + inset, r.Width - 2 * inset, r.Height - 2 * inset);
                // Akzent als Grundfarbe – so zeigt auch Windows die gewählte Farbe (Bedienelemente nutzen hellere/dunklere Abstufungen)
                Color c = i == AccentRow ? Palette.AccentBase : Parse(custom);
                // Ring: gewählt kräftig, beim Überfahren dünn, Tastaturfokus gepunktet
                if (i == sel || (i == hot && Enabled))
                {
                    float w = i == sel ? 2 * u : 1;
                    using (var p = Palette.Round(new RectangleF(r.X + w / 2, r.Y + w / 2, r.Width - w, r.Height - w), 6 * u))
                    using (var pen = new Pen(!Enabled ? Palette.Disabled : i == sel ? Palette.Fore : Palette.BorderStrong, w)) g.DrawPath(pen, p);
                }
                else if (Focused && ShowFocusCues && i == focusRow)
                    using (var p = Palette.Round(new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1), 6 * u))
                    using (var pen = new Pen(Palette.ForeDim) { DashStyle = DashStyle.Dot }) g.DrawPath(pen, p);
                var edge = new RectangleF(inner.X + 0.5f, inner.Y + 0.5f, inner.Width - 1, inner.Height - 1);
                if (c == Color.Empty)
                {
                    // noch keine eigene Farbe: neutrales Feld mit "+"
                    using (var p = Palette.Round(inner, 4 * u)) using (var b = new SolidBrush(Palette.Surface)) g.FillPath(b, p);
                    using (var p = Palette.Round(edge, 4 * u)) using (var pen = new Pen(Palette.Border)) g.DrawPath(pen, p);
                    float cx = inner.X + inner.Width / 2f, cy = inner.Y + inner.Height / 2f, l = 5 * u;
                    using (var pen = new Pen(Enabled ? Palette.ForeDim : Palette.Disabled, 1.4f * u))
                    {
                        g.DrawLine(pen, cx - l, cy, cx + l, cy);
                        g.DrawLine(pen, cx, cy - l, cx, cy + l);
                    }
                }
                else
                {
                    if (!Enabled) c = Palette.Mix(c, Palette.Window, 0.65f);
                    using (var p = Palette.Round(inner, 4 * u)) using (var b = new SolidBrush(c)) g.FillPath(b, p);
                    // feine Kante, damit helle/dunkle Farben sich vom Hintergrund abheben
                    using (var p = Palette.Round(edge, 4 * u))
                    using (var pen = new Pen(Color.FromArgb(Palette.Dark ? 40 : 30, Palette.Dark ? Color.White : Color.Black))) g.DrawPath(pen, p);
                }
                // Windows-Akzentfarbe: kleines 2×2-Raster als Zeichen "folgt Windows"
                if (i == AccentRow)
                {
                    bool light = c.R * 0.299 + c.G * 0.587 + c.B * 0.114 > 150;
                    Color mark = Color.FromArgb(Enabled ? 220 : 120, light ? Color.Black : Color.White);
                    int q = Math.Max(2, Dpi.S(3)), gp = Math.Max(1, Dpi.S(1));
                    int mx = inner.X + (inner.Width - 2 * q - gp) / 2, my = inner.Y + (inner.Height - 2 * q - gp) / 2;
                    var old = g.SmoothingMode;
                    g.SmoothingMode = SmoothingMode.None;
                    g.PixelOffsetMode = PixelOffsetMode.None;
                    using (var b = new SolidBrush(mark))
                        for (int k = 0; k < 4; k++) g.FillRectangle(b, mx + (k % 2) * (q + gp), my + (k / 2) * (q + gp), q, q);
                    g.SmoothingMode = old;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                }
                var row = RowRect(i);
                int tx = Tile + Dpi.S(10);
                TextRenderer.DrawText(g, L.T(i == AccentRow ? "settings.iconColor.accent" : "settings.iconColor.custom"), Font,
                    new Rectangle(tx, row.Y, Width - tx, row.Height), Enabled ? Palette.Fore : Palette.Disabled,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
        }
    }

    // Farbraster im Popup des eigenen Farbfelds; unten "Weitere Farben…" (Windows-Farbdialog)
    class ColorGrid : Control
    {
        const int Cols = 13, Rows = 6;
        // 12 Farbtöne + Grau, je 6 Helligkeiten
        static readonly float[] Hues = { 0, 20, 40, 55, 90, 140, 170, 195, 215, 245, 280, 320 };
        static readonly float[] Light = { 0.82f, 0.70f, 0.58f, 0.47f, 0.37f, 0.27f };
        readonly Color[] colors = new Color[Cols * Rows];
        readonly Color current;
        int hot = -1, focusIndex = -1;
        readonly int tile, gap, pad, moreH;
        public event Action<Color> Chosen;
        public event Action More;

        public ColorGrid(Color current)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            this.current = current;
            Font = Theme.MenuFont;
            Cursor = Cursors.Hand;
            tile = Dpi.S(22); gap = Dpi.S(4); pad = Dpi.S(8); moreH = Dpi.S(34);
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols; c++)
                    colors[r * Cols + c] = c == Cols - 1
                        ? FromHsl(0, 0, 0.85f - r * 0.14f)                       // letzte Spalte: Grautöne
                        : FromHsl(Hues[c], 0.75f, Light[r]);
            for (int i = 0; i < colors.Length; i++) if (colors[i].ToArgb() == current.ToArgb()) focusIndex = i;
            Size = new Size(2 * pad + Cols * tile + (Cols - 1) * gap, 2 * pad + Rows * tile + (Rows - 1) * gap + Dpi.S(4) + moreH);
        }

        static Color FromHsl(float h, float s, float l)
        {
            float c = (1 - Math.Abs(2 * l - 1)) * s, x = c * (1 - Math.Abs(h / 60f % 2 - 1)), m = l - c / 2;
            float r = 0, g = 0, b = 0;
            if (h < 60) { r = c; g = x; } else if (h < 120) { r = x; g = c; } else if (h < 180) { g = c; b = x; }
            else if (h < 240) { g = x; b = c; } else if (h < 300) { r = x; b = c; } else { r = c; b = x; }
            return Color.FromArgb((int)Math.Round((r + m) * 255), (int)Math.Round((g + m) * 255), (int)Math.Round((b + m) * 255));
        }

        Rectangle TileRect(int i) { return new Rectangle(pad + (i % Cols) * (tile + gap), pad + (i / Cols) * (tile + gap), tile, tile); }
        Rectangle MoreRect { get { return new Rectangle(Dpi.S(4), Height - moreH - Dpi.S(4), Width - Dpi.S(8), moreH); } }

        // Index des Felds, colors.Length = "Weitere Farben…", -1 = nichts
        int IndexAt(Point p)
        {
            for (int i = 0; i < colors.Length; i++) if (TileRect(i).Contains(p)) return i;
            return MoreRect.Contains(p) ? colors.Length : -1;
        }

        void Choose(int i)
        {
            if (i >= 0 && i < colors.Length) { if (Chosen != null) Chosen(colors[i]); }
            else if (i == colors.Length && More != null) More();
        }

        protected override void OnMouseMove(MouseEventArgs e) { int i = IndexAt(e.Location); if (i != hot) { hot = i; Invalidate(); } base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { hot = -1; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseClick(MouseEventArgs e) { if (e.Button == MouseButtons.Left) Choose(IndexAt(e.Location)); base.OnMouseClick(e); }

        protected override bool IsInputKey(Keys k)
        {
            return k == Keys.Left || k == Keys.Right || k == Keys.Up || k == Keys.Down || k == Keys.Enter || base.IsInputKey(k);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            int n = colors.Length, f = focusIndex < 0 ? 0 : focusIndex;
            if (e.KeyCode == Keys.Left && f < n) f = Math.Max(0, f - 1);
            else if (e.KeyCode == Keys.Right && f < n) f = Math.Min(n - 1, f + 1);
            else if (e.KeyCode == Keys.Up) f = f == n ? n - Cols : Math.Max(f % Cols, f - Cols);
            else if (e.KeyCode == Keys.Down) f = f + Cols < n ? f + Cols : n;
            else if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) { Choose(f); return; }
            focusIndex = f;
            Invalidate();
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            Color back = Palette.Dark ? Color.FromArgb(44, 44, 44) : Color.FromArgb(249, 249, 249);
            Color hover = Palette.Dark ? Color.FromArgb(62, 62, 62) : Color.FromArgb(232, 232, 232);
            g.Clear(back);
            float u = Dpi.F;
            for (int i = 0; i < colors.Length; i++)
            {
                var r = TileRect(i);
                bool sel = colors[i].ToArgb() == current.ToArgb();
                using (var p = Palette.Round(r, 3 * u))
                using (var b = new SolidBrush(colors[i])) g.FillPath(b, p);
                if (sel || i == hot || i == focusIndex)
                {
                    // Ring außen um das Feld (gewählt kräftig, sonst dünn)
                    float w = sel ? 2 * u : 1;
                    var rr = new RectangleF(r.X - 2 * u + w / 2, r.Y - 2 * u + w / 2, r.Width + 4 * u - w, r.Height + 4 * u - w);
                    using (var p = Palette.Round(rr, 4 * u))
                    using (var pen = new Pen(sel ? Palette.Fore : Palette.BorderStrong, w)) g.DrawPath(pen, p);
                }
            }
            var m = MoreRect;
            if (hot == colors.Length || focusIndex == colors.Length)
                using (var p = Palette.Round(new RectangleF(m.X, m.Y + u, m.Width, m.Height - 2 * u), 4 * u))
                using (var b = new SolidBrush(hover)) g.FillPath(b, p);
            TextRenderer.DrawText(g, L.T("settings.iconColor.more"), Font, new Rectangle(m.X + Dpi.S(12), m.Y, m.Width - Dpi.S(24), m.Height),
                Palette.Fore, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    // Schriftmaße so, wie GDI sie rastert (für bündige Grundlinien verschiedener Schriftgrößen)
    static class FontMetrics
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct TEXTMETRIC
        {
            public int tmHeight, tmAscent, tmDescent, tmInternalLeading, tmExternalLeading, tmAveCharWidth, tmMaxCharWidth,
                       tmWeight, tmOverhang, tmDigitizedAspectX, tmDigitizedAspectY;
            public char tmFirstChar, tmLastChar, tmDefaultChar, tmBreakChar;
            public byte tmItalic, tmUnderlined, tmStruckOut, tmPitchAndFamily, tmCharSet;
        }

        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] static extern bool GetTextMetrics(IntPtr hdc, out TEXTMETRIC tm);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);

        static readonly Dictionary<string, int[]> cache = new Dictionary<string, int[]>();

        public static int Ascent(Font f) { return Get(f)[0]; }
        public static int Height(Font f) { return Get(f)[1]; }

        static int[] Get(Font f)
        {
            string key = f.Name + "|" + f.SizeInPoints + "|" + (int)f.Style;
            int[] v;
            if (cache.TryGetValue(key, out v)) return v;
            float px = f.SizeInPoints / 72f * 96f * Dpi.F, em = f.FontFamily.GetEmHeight(f.Style);
            v = new[] { (int)Math.Round(f.FontFamily.GetCellAscent(f.Style) * px / em), (int)Math.Ceiling(f.FontFamily.GetLineSpacing(f.Style) * px / em) };
            try
            {
                using (var g = Graphics.FromHwnd(IntPtr.Zero))
                {
                    IntPtr hdc = g.GetHdc(), hfont = f.ToHfont();
                    try
                    {
                        IntPtr old = SelectObject(hdc, hfont);
                        TEXTMETRIC tm;
                        if (GetTextMetrics(hdc, out tm)) v = new[] { tm.tmAscent, tm.tmHeight };
                        SelectObject(hdc, old);
                    }
                    finally { DeleteObject(hfont); g.ReleaseHdc(hdc); }
                }
            }
            catch (Exception) { }
            cache[key] = v;
            return v;
        }
    }

    // Menü-Überschrift (fett, nicht anklickbar), optional mit grauem Zusatz wie "nicht gefunden"
    class HeaderMenuItem : ToolStripMenuItem
    {
        public string Note;
        public bool Bold = true;   // false: normale Zeile (z. B. "Mikrofon  nicht gefunden" statt Untermenü)

        public HeaderMenuItem(string text, string note) : base(text)
        {
            Note = note;
            Enabled = false;
            Tag = ModernRenderer.HeaderTag;
        }
    }

    // Offene Auswahlliste (ohne Aufklappen): eine Zeile pro Eintrag, gewählter Eintrag hinterlegt mit Akzentstrich
    // Anzeigenamen für Geräte: Windows-Zusatz in Klammern weg ("Beyer MMX 330 (2- USB PnP Audio Device)" → "Beyer MMX 330");
    // bei einem einzelnen Wort wie "Lautsprecher (Stream To Speaker)" bleibt der Zusatz, sonst wäre der Name nichtssagend.
    // In Listen: würden zwei Geräte gleich heißen, behalten beide den vollen Namen.
    static class DeviceNames
    {
        public static string Strip(string name)
        {
            if (string.IsNullOrEmpty(name)) return name;
            int i = name.IndexOf(" (");
            return i > 0 && name.Substring(0, i).Trim().IndexOf(' ') > 0 ? name.Substring(0, i) : name;
        }

        public static List<string> Short(List<string> full)
        {
            var s = full.ConvertAll(Strip);
            for (int i = 0; i < s.Count; i++)
            {
                string n = s[i];
                if (s.FindAll(x => x == n).Count > 1) s[i] = full[i];
            }
            return s;
        }
    }

    class DeviceList : ModernControl
    {
        readonly List<string> items = new List<string>();
        int selected = -1, hot = -1;
        public event EventHandler SelectedIndexChanged;

        public static int RowHeight { get { return Dpi.S(30); } }

        public DeviceList() { Cursor = Cursors.Hand; }

        // volle Namen als Tooltip (Liste zeigt die gekürzten); null = keine
        public List<string> Tips;
        readonly ToolTip tip = new ToolTip();
        protected override void Dispose(bool disposing) { if (disposing) tip.Dispose(); base.Dispose(disposing); }

        public int SelectedIndex { get { return selected; } }

        // Einträge setzen, ohne SelectedIndexChanged auszulösen
        public void SetItems(IEnumerable<string> list, int index)
        {
            items.Clear();
            items.AddRange(list);
            selected = index;
            hot = -1;
            Invalidate();
        }

        public int PreferredRowsHeight { get { return Math.Max(1, items.Count) * RowHeight; } }

        int IndexAt(int y) { int i = y / RowHeight; return y >= 0 && i < items.Count ? i : -1; }

        void Choose(int i)
        {
            if (!Enabled || i < 0 || i >= items.Count || i == selected) return;
            selected = i;
            Invalidate();
            if (SelectedIndexChanged != null) SelectedIndexChanged(this, EventArgs.Empty);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int i = IndexAt(e.Y);
            if (i != hot)
            {
                hot = i;
                Invalidate();
                // Tooltip nur, wenn der volle Name länger ist als der angezeigte
                string full = Tips != null && i >= 0 && i < Tips.Count && i < items.Count && Tips[i] != items[i] ? Tips[i] : null;
                tip.SetToolTip(this, full);
            }
            base.OnMouseMove(e);
        }
        protected override void OnMouseLeave(EventArgs e) { hot = -1; base.OnMouseLeave(e); }
        protected override void OnMouseClick(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { Focus(); Choose(IndexAt(e.Y)); } base.OnMouseClick(e); }

        protected override bool IsInputKey(Keys k) { return k == Keys.Up || k == Keys.Down || base.IsInputKey(k); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Down && selected < items.Count - 1) Choose(selected + 1);
            else if (e.KeyCode == Keys.Up && selected > 0) Choose(selected - 1);
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Palette.PrepareBackground(this, g);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float u = Dpi.F;
            int rh = RowHeight;
            for (int i = 0; i < items.Count; i++)
            {
                var r = new RectangleF(0.5f, i * rh + 1.5f * u, Width - 1, rh - 3 * u);
                bool sel = i == selected, isHot = i == hot && Enabled;
                if (sel || isHot)
                    using (var p = Palette.Round(r, 4 * u))
                    using (var b = new SolidBrush(sel && !isHot ? Palette.Surface : Palette.SurfaceHover)) g.FillPath(b, p);
                if (sel)
                {
                    float h = 14 * u;
                    using (var p = Palette.Round(new RectangleF(r.X + 5 * u, r.Y + (r.Height - h) / 2, 3 * u, h), 1.5f * u))
                    using (var b = new SolidBrush(Palette.Accent)) g.FillPath(b, p);
                }
                TextRenderer.DrawText(g, items[i], Font, new Rectangle(Dpi.S(14), i * rh, Width - Dpi.S(20), rh),
                    Enabled ? Palette.Fore : Palette.Disabled,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            }
            if (Focused && ShowFocusCues)
                using (var p = Palette.Round(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), 4 * u))
                using (var pen = new Pen(Palette.Accent)) g.DrawPath(pen, p);
        }
    }

    class ModernSlider : ModernControl
    {
        static int ThumbSize { get { return Dpi.S(20); } }
        int value;
        public int Minimum = 0, Maximum = 100;
        public event EventHandler ValueChanged;
        // Wert festgelegt: Maus losgelassen, Mausrad oder Taste (nicht bei jedem Schritt während des Ziehens)
        public event EventHandler ValueCommitted;
        public bool Dragging { get; private set; }

        public ModernSlider() { Size = new Size(280, 28); }

        void Commit() { if (ValueCommitted != null) ValueCommitted(this, EventArgs.Empty); }

        public int Value
        {
            get { return value; }
            set
            {
                int v = Math.Max(Minimum, Math.Min(Maximum, value));
                if (v == this.value) return;
                this.value = v;
                Invalidate();
                if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
            }
        }

        // Wert setzen, ohne ValueChanged auszulösen
        public void SetValueSilently(int v)
        {
            value = Math.Max(Minimum, Math.Min(Maximum, v));
            Invalidate();
        }

        float TrackLeft { get { return ThumbSize / 2f; } }
        float TrackRight { get { return Width - ThumbSize / 2f; } }

        int ValueFromX(int x)
        {
            float t = (x - TrackLeft) / Math.Max(1, TrackRight - TrackLeft);
            t = Math.Max(0, Math.Min(1, t));
            return Minimum + (int)Math.Round(t * (Maximum - Minimum));
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && Enabled)
            {
                Focus();
                Dragging = true;
                Capture = true;
                Value = ValueFromX(e.X);
                Invalidate();
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (Dragging) Value = ValueFromX(e.X);
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            bool was = Dragging;
            Dragging = false;
            Capture = false;
            Invalidate();
            if (was) Commit();
            base.OnMouseUp(e);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (Enabled) { Value += Math.Sign(e.Delta) * 2; Commit(); }
            base.OnMouseWheel(e);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            return keyData == Keys.Left || keyData == Keys.Right || keyData == Keys.Up || keyData == Keys.Down || base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Down) Value -= 1;
            else if (e.KeyCode == Keys.Right || e.KeyCode == Keys.Up) Value += 1;
            else if (e.KeyCode == Keys.PageDown) Value -= 10;
            else if (e.KeyCode == Keys.PageUp) Value += 10;
            if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Down || e.KeyCode == Keys.Right || e.KeyCode == Keys.Up ||
                e.KeyCode == Keys.PageDown || e.KeyCode == Keys.PageUp) Commit();
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Palette.PrepareBackground(this, g);
            // Spur exakt aufs Pixelraster legen: Koordinate n = Pixelkante (PixelOffsetMode.Half) und ganzzahlige
            // Ober-/Unterkante – sonst verschmiert die 4-px-Spur auf 5 halbtransparente Zeilen
            g.PixelOffsetMode = PixelOffsetMode.Half;
            float u = Dpi.F;
            int trackH = Math.Max(2, (int)Math.Round(4 * u));
            int trackTop = (Height - trackH) / 2;
            float cy = trackTop + trackH / 2f;
            float t = (float)(value - Minimum) / Math.Max(1, Maximum - Minimum);
            float x = (float)Math.Round(TrackLeft + t * (TrackRight - TrackLeft));
            Color fill = Enabled ? Palette.Accent : Palette.Disabled;

            using (var p = Palette.Round(new RectangleF(TrackLeft, trackTop, TrackRight - TrackLeft, trackH), trackH / 2f))
            using (var b = new SolidBrush(Palette.BorderStrong)) g.FillPath(b, p);
            if (x > TrackLeft)
                using (var p = Palette.Round(new RectangleF(TrackLeft, trackTop, x - TrackLeft, trackH), trackH / 2f))
                using (var b = new SolidBrush(fill)) g.FillPath(b, p);

            // Griff im Windows-11-Stil: heller Ring, Akzent-Punkt in der Mitte; Rand auf halben Pixeln = scharfe 1-px-Linie
            var outer = new RectangleF(x - ThumbSize / 2f + 0.5f, cy - ThumbSize / 2f + 0.5f, ThumbSize - 1, ThumbSize - 1);
            using (var b = new SolidBrush(Palette.Thumb)) g.FillEllipse(b, outer);
            using (var pen = new Pen(Palette.Border)) g.DrawEllipse(pen, outer);
            float inner = (!Enabled ? 10 : Dragging ? 9 : hover ? 14 : 11) * u;
            using (var b = new SolidBrush(fill)) g.FillEllipse(b, x - inner / 2, cy - inner / 2, inner, inner);
            if (Focused && ShowFocusCues)
                using (var pen = new Pen(Palette.Fore, 1f)) g.DrawEllipse(pen, outer.X - 2 * u, outer.Y - 2 * u, outer.Width + 4 * u, outer.Height + 4 * u);
        }
    }

    // Ein/Aus-Schalter im Windows-11-Stil mit Beschriftung
    class ToggleSwitch : ModernControl
    {
        bool isOn;
        public event EventHandler CheckedChanged;

        public ToggleSwitch() { Size = new Size(328, 24); Cursor = Cursors.Hand; }

        public bool Checked
        {
            get { return isOn; }
            set
            {
                if (value == isOn) return;
                isOn = value;
                Invalidate();
                if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty);
            }
        }

        protected override void OnClick(EventArgs e) { Focus(); Checked = !Checked; base.OnClick(e); }
        protected override void OnKeyUp(KeyEventArgs e) { if (e.KeyCode == Keys.Space) Checked = !Checked; base.OnKeyUp(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Palette.PrepareBackground(this, g);
            float u = Dpi.F;
            var r = new RectangleF(0.5f, (Height - 20 * u) / 2f + 0.5f, 40 * u, 19 * u);
            float knob = (hover && Enabled ? 14 : 12) * u;
            using (var p = Palette.Round(r, 9.5f * u))
            {
                if (!Enabled)
                {
                    using (var pen = new Pen(Palette.Disabled)) g.DrawPath(pen, p);
                    using (var b = new SolidBrush(Palette.Disabled))
                        g.FillEllipse(b, isOn ? r.Right - 5 * u - knob : r.Left + 5 * u, r.Top + (r.Height - knob) / 2, knob, knob);
                }
                else if (isOn)
                {
                    using (var b = new SolidBrush(hover ? Palette.AccentHover : Palette.Accent)) g.FillPath(b, p);
                    using (var b = new SolidBrush(Palette.OnAccent))
                        g.FillEllipse(b, r.Right - 5 * u - knob, r.Top + (r.Height - knob) / 2, knob, knob);
                }
                else
                {
                    using (var b = new SolidBrush(hover ? Palette.SurfaceHover : Palette.Surface)) g.FillPath(b, p);
                    using (var pen = new Pen(Palette.ForeDim)) g.DrawPath(pen, p);
                    using (var b = new SolidBrush(Palette.ForeDim))
                        g.FillEllipse(b, r.Left + 5 * u, r.Top + (r.Height - knob) / 2, knob, knob);
                }
            }
            if (Focused && ShowFocusCues)
                using (var p = Palette.Round(new RectangleF(r.X - 2 * u, r.Y - 2 * u, r.Width + 4 * u, r.Height + 4 * u), 11.5f * u))
                using (var pen = new Pen(Palette.Fore)) g.DrawPath(pen, p);
            TextRenderer.DrawText(g, Text, Font, new Rectangle(Dpi.S(54), 0, Width - Dpi.S(54), Height), Enabled ? Palette.Fore : Palette.Disabled,
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    // Kontrollkästchen im Stil von Windows 11 (abgerundetes Quadrat, Häkchen in Akzentfarbe)
    class ModernCheckBox : ModernControl
    {
        bool isChecked;
        public event EventHandler CheckedChanged;

        public ModernCheckBox() { Size = new Size(328, 24); Cursor = Cursors.Hand; }

        public bool Checked
        {
            get { return isChecked; }
            set
            {
                if (value == isChecked) return;
                isChecked = value;
                Invalidate();
                if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty);
            }
        }

        protected override void OnClick(EventArgs e) { Focus(); Checked = !Checked; base.OnClick(e); }
        protected override void OnKeyUp(KeyEventArgs e) { if (e.KeyCode == Keys.Space) Checked = !Checked; base.OnKeyUp(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Palette.PrepareBackground(this, g);
            float u = Dpi.F;
            var r = new RectangleF(0.5f, (Height - 18 * u) / 2f + 0.5f, 18 * u, 18 * u);
            using (var p = Palette.Round(r, 4 * u))
            {
                if (isChecked)
                {
                    using (var b = new SolidBrush(hover ? Palette.AccentHover : Palette.Accent)) g.FillPath(b, p);
                    using (var pen = new Pen(Palette.OnAccent, 1.6f * u) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                        g.DrawLines(pen, new[] { new PointF(r.X + 4.5f * u, r.Y + 9.5f * u), new PointF(r.X + 7.5f * u, r.Y + 12.5f * u), new PointF(r.X + 13.5f * u, r.Y + 5.5f * u) });
                }
                else
                {
                    using (var b = new SolidBrush(hover ? Palette.SurfaceHover : Palette.Surface)) g.FillPath(b, p);
                    using (var pen = new Pen(Palette.ForeDim)) g.DrawPath(pen, p);
                }
            }
            if (Focused && ShowFocusCues)
                using (var p = Palette.Round(new RectangleF(r.X - 2 * u, r.Y - 2 * u, r.Width + 4 * u, r.Height + 4 * u), 6 * u))
                using (var pen = new Pen(Palette.Fore)) g.DrawPath(pen, p);
            TextRenderer.DrawText(g, Text, Font, new Rectangle(Dpi.S(28), 0, Width - Dpi.S(28), Height), Palette.Fore,
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    // Position der Statusmeldung: kleiner Bildschirm mit 3×3 Feldern, gewähltes Feld in Akzentfarbe
    class PositionPicker : ModernControl
    {
        string value = "tc";
        int hot = -1, focusIndex;
        readonly ToolTip tip = new ToolTip();
        public event EventHandler ValueChanged;

        public PositionPicker() { Size = new Size(256, 102); Cursor = Cursors.Hand; }

        public string Value
        {
            get { return value; }
            set { int i = Array.IndexOf(Settings.OverlayPositions, value); this.value = i >= 0 ? value : "tc"; focusIndex = Math.Max(0, i); Invalidate(); }
        }

        int Selected { get { return Array.IndexOf(Settings.OverlayPositions, value); } }

        RectangleF Cell(int i)
        {
            float u = Dpi.F, pad = 8 * u, gap = 6 * u;
            float cw = (Width - 1 - 2 * pad - 2 * gap) / 3f, ch = (Height - 1 - 2 * pad - 2 * gap) / 3f;
            return new RectangleF((float)Math.Round(0.5f + pad + (i % 3) * (cw + gap)), (float)Math.Round(0.5f + pad + (i / 3) * (ch + gap)),
                                  (float)Math.Round(cw), (float)Math.Round(ch));
        }

        int IndexAt(Point p) { for (int i = 0; i < 9; i++) if (Cell(i).Contains(p)) return i; return -1; }

        // Klick auf das schon gewählte Feld: Reselected (z. B. Beispielmeldung nochmal zeigen)
        public event EventHandler Reselected;

        void Choose(int i, bool click = false)
        {
            if (i < 0 || !Enabled) return;
            focusIndex = i;
            string v = Settings.OverlayPositions[i];
            if (v == value) { if (click && Reselected != null) Reselected(this, EventArgs.Empty); return; }
            value = v;
            Invalidate();
            if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int i = IndexAt(e.Location);
            if (i != hot) { hot = i; tip.SetToolTip(this, i >= 0 ? L.T("settings.overlay.pos." + Settings.OverlayPositions[i]) : null); Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e) { hot = -1; base.OnMouseLeave(e); }
        protected override void OnMouseClick(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { Focus(); Choose(IndexAt(e.Location), true); } base.OnMouseClick(e); }
        protected override bool IsInputKey(Keys k) { return k == Keys.Left || k == Keys.Right || k == Keys.Up || k == Keys.Down || base.IsInputKey(k); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            int f = focusIndex;
            if (e.KeyCode == Keys.Left && f % 3 > 0) f--;
            else if (e.KeyCode == Keys.Right && f % 3 < 2) f++;
            else if (e.KeyCode == Keys.Up && f >= 3) f -= 3;
            else if (e.KeyCode == Keys.Down && f < 6) f += 3;
            if (f != focusIndex) Choose(f);   // Pfeiltasten wählen direkt
            base.OnKeyDown(e);
        }

        protected override void Dispose(bool disposing) { if (disposing) tip.Dispose(); base.Dispose(disposing); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Palette.PrepareBackground(this, g);
            float u = Dpi.F;
            // Bildschirm: Fläche mit Rahmen
            using (var p = Palette.Round(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), 6 * u))
            {
                using (var b = new SolidBrush(Palette.Surface)) g.FillPath(b, p);
                using (var pen = new Pen(Focused && ShowFocusCues ? Palette.Accent : Palette.Border)) g.DrawPath(pen, p);
            }
            int sel = Selected;
            for (int i = 0; i < 9; i++)
            {
                var r = Cell(i);
                bool isSel = i == sel, isHot = i == hot && Enabled;
                Color fill = isSel ? (Enabled ? (isHot ? Palette.AccentHover : Palette.Accent) : Palette.Disabled)
                                   : isHot ? Palette.SurfaceHover : Palette.Window;
                using (var p = Palette.Round(r, 4 * u))
                {
                    using (var b = new SolidBrush(fill)) g.FillPath(b, p);
                    if (!isSel)
                        using (var p2 = Palette.Round(new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1), 4 * u))
                        using (var pen = new Pen(isHot ? Palette.BorderStrong : Palette.Border)) g.DrawPath(pen, p2);
                }
            }
        }
    }

    // Feld zum Aufnehmen einer Tastenkombination: anklicken, Kombination drücken (Esc = abbrechen).
    // Erlaubt: mindestens Strg oder Alt (sonst würde das Kürzel normales Tippen stören) plus eine weitere Taste.
    class HotkeyBox : ModernControl
    {
        uint mods, vk;
        bool recording;
        public event EventHandler Changed;

        public HotkeyBox() { Size = new Size(256, 32); Cursor = Cursors.Hand; }

        public uint Mods { get { return mods; } }
        public uint Vk { get { return vk; } }
        public void SetKeys(uint m, uint k) { mods = m; vk = k; Invalidate(); }

        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { Focus(); recording = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnLostFocus(EventArgs e) { recording = false; base.OnLostFocus(e); }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (!recording)
            {
                if (keyData == Keys.Enter || keyData == Keys.Space) { recording = true; Invalidate(); return true; }
                return base.ProcessCmdKey(ref msg, keyData);
            }
            var key = keyData & Keys.KeyCode;
            if (key == Keys.Escape) { recording = false; Invalidate(); return true; }
            if (key == Keys.ControlKey || key == Keys.Menu || key == Keys.ShiftKey || key == Keys.LWin || key == Keys.RWin) return true;
            uint m = 0;
            if ((keyData & Keys.Control) != 0) m |= HotkeySetting.ModCtrl;
            if ((keyData & Keys.Alt) != 0) m |= HotkeySetting.ModAlt;
            if ((keyData & Keys.Shift) != 0) m |= HotkeySetting.ModShift;
            if ((m & (HotkeySetting.ModCtrl | HotkeySetting.ModAlt)) == 0) return true;   // ohne Strg/Alt: weiter warten
            recording = false;
            mods = m; vk = (uint)key;
            Invalidate();
            if (Changed != null) Changed(this, EventArgs.Empty);
            return true;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Palette.PrepareBackground(this, g);
            float u = Dpi.F;
            var r = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
            using (var p = Palette.Round(r, 5 * u))
            {
                using (var b = new SolidBrush(!Enabled ? Palette.Surface : hover ? Palette.SurfaceHover : Palette.Surface)) g.FillPath(b, p);
                using (var pen = new Pen(recording ? Palette.Accent : Palette.Border, recording ? 1.5f * u : 1f)) g.DrawPath(pen, p);
            }
            string text = recording ? L.T("settings.hotkey.press") : HotkeySetting.Text(mods, vk);
            TextRenderer.DrawText(g, text, Font, new Rectangle(Dpi.S(11), 0, Width - Dpi.S(22), Height),
                !Enabled ? Palette.Disabled : recording ? Palette.ForeDim : Palette.Fore,
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    // Link in Akzentfarbe, beim Überfahren unterstrichen; öffnet im Standardbrowser
    class LinkText : Control
    {
        public string Url;
        bool hover;

        public LinkText()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            try
            {
                // Läuft die App mit Admin-Rechten, würde der Browser sonst ebenfalls mit Admin-Rechten starten –
                // über explorer.exe öffnet ihn die normale Windows-Sitzung
                if (Elevation.IsElevated) Process.Start("explorer.exe", "\"" + Url + "\"");
                else Process.Start(Url);
            }
            catch (Exception) { }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Palette.PrepareBackground(this, e.Graphics);
            using (var f = new Font(Font, hover ? FontStyle.Underline : FontStyle.Regular))
                TextRenderer.DrawText(e.Graphics, Text, f, ClientRectangle, Palette.Accent,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }

    // Kleines Zustands-Abzeichen: farbiger Punkt + kurzer Text auf leicht abgesetzter, runder Fläche
    class StatusBadge : Control
    {
        public Color Dot = Color.Gray;

        public StatusBadge()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Palette.PrepareBackground(this, g);
            float u = Dpi.F;
            string text = Text;
            int tw = TextRenderer.MeasureText(g, text, Font, Size, TextFormatFlags.NoPadding).Width;
            float w = Math.Min(Width - 1, tw + 34 * u);
            var r = new RectangleF(Width - 1 - w + 0.5f, 0.5f, w, Height - 1);   // rechtsbündig
            using (var p = Palette.Round(r, (Height - 1) / 2f))
            {
                using (var b = new SolidBrush(Palette.Surface)) g.FillPath(b, p);
                using (var pen = new Pen(Palette.Border)) g.DrawPath(pen, p);
            }
            float d = 8 * u;
            using (var b = new SolidBrush(Dot)) g.FillEllipse(b, r.X + 12 * u, (Height - d) / 2f, d, d);
            // Versalien optisch mittig (VerticalCenter mittelt die ganze Zeilenbox – Text hing 1–2 px zu tief):
            // Grundlinie = Mitte + halbe Versalhöhe (≈ 0,7 em)
            float em = Font.SizeInPoints / 72f * 96f * u;
            int top = (int)Math.Round(Height / 2f + 0.35f * em - FontMetrics.Ascent(Font));
            TextRenderer.DrawText(g, text, Font, new Rectangle((int)(r.X + 26 * u), top, (int)(w - 26 * u), FontMetrics.Height(Font)), Palette.Fore,
                TextFormatFlags.Top | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        }
    }

    // Auswahlknopf (Windows-11-Stil); Gruppenlogik macht der Aufrufer
    class ModernRadio : ModernControl
    {
        bool isChecked;
        public event EventHandler CheckedChanged;

        public ModernRadio() { Size = new Size(328, 32); Cursor = Cursors.Hand; }

        public bool Checked
        {
            get { return isChecked; }
            set
            {
                if (value == isChecked) return;
                isChecked = value;
                Invalidate();
                if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty);
            }
        }

        protected override void OnClick(EventArgs e) { Focus(); Checked = true; base.OnClick(e); }
        protected override void OnKeyUp(KeyEventArgs e) { if (e.KeyCode == Keys.Space) Checked = true; base.OnKeyUp(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Palette.PrepareBackground(this, g);
            float u = Dpi.F, d = 20 * u;
            var r = new RectangleF(0.5f, (Height - d) / 2f, d - 1, d - 1);
            if (isChecked)
            {
                // gefüllter Akzentkreis mit Punkt (beim Überfahren etwas größer)
                using (var b = new SolidBrush(hover ? Palette.AccentHover : Palette.Accent)) g.FillEllipse(b, r);
                float dot = (hover ? 10 : 8) * u;
                using (var b = new SolidBrush(Palette.OnAccent))
                    g.FillEllipse(b, r.X + (r.Width - dot) / 2f, r.Y + (r.Height - dot) / 2f, dot, dot);
            }
            else
            {
                using (var b = new SolidBrush(hover ? Palette.SurfaceHover : Palette.Surface)) g.FillEllipse(b, r);
                using (var pen = new Pen(Palette.ForeDim)) g.DrawEllipse(pen, r);
            }
            if (Focused && ShowFocusCues)
                using (var pen = new Pen(Palette.Fore)) g.DrawEllipse(pen, r.X - 2 * u, r.Y - 2 * u, r.Width + 4 * u, r.Height + 4 * u);
            TextRenderer.DrawText(g, Text, Font, new Rectangle(Dpi.S(30), 0, Width - Dpi.S(30), Height), Enabled ? Palette.Fore : Palette.Disabled,
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    // Eingabefeld mit abgerundetem Rahmen und Akzentlinie bei Fokus
    class ModernTextBox : Control
    {
        public readonly TextBox Box = new TextBox { BorderStyle = BorderStyle.None, AutoSize = false };

        public ModernTextBox()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Size = new Size(328, 36);
            Controls.Add(Box);
            Box.FontChanged += (s, e) => PerformLayout();
            Box.GotFocus += (s, e) => Invalidate();
            Box.LostFocus += (s, e) => Invalidate();
        }

        public override string Text { get { return Box.Text; } set { Box.Text = value; } }

        protected override void OnGotFocus(EventArgs e) { Box.Focus(); base.OnGotFocus(e); }
        protected override void OnFontChanged(EventArgs e) { Box.Font = Font; PerformLayout(); base.OnFontChanged(e); }

        protected override void OnLayout(LayoutEventArgs e)
        {
            // Höhe aus der tatsächlichen Schrift berechnen, damit Unterlängen (g, p, y) nicht abgeschnitten werden
            int h = TextRenderer.MeasureText("Ágjpy", Box.Font).Height + 4;
            Box.SetBounds(Dpi.S(11), Math.Max(2, (Height - h) / 2), Width - Dpi.S(22), h);
            base.OnLayout(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Palette.PrepareBackground(this, g);
            var r = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
            using (var p = Palette.Round(r, Dpi.S(5f)))
            {
                using (var b = new SolidBrush(Palette.Surface)) g.FillPath(b, p);
                using (var pen = new Pen(Palette.Border)) g.DrawPath(pen, p);
            }
            if (Box.Focused)
                using (var pen = new Pen(Palette.Accent, Dpi.S(2f)))
                    g.DrawLine(pen, Dpi.S(5f), Height - Dpi.S(1.5f), Width - Dpi.S(5f), Height - Dpi.S(1.5f));
        }
    }

    // ======================= Fenster =======================

    static class Dialogs
    {
        const int Width = 380, TextWidth = 344;

        static ModernForm NewDialog(string title)
        {
            return new ModernForm
            {
                Text = title,
                FormBorderStyle = FormBorderStyle.FixedSingle,
                MinimizeBox = false,
                MaximizeBox = false,
                StartPosition = FormStartPosition.CenterScreen
            };
        }

        // Text oben, Höhe passt sich dem Text an. Rückgabe: y-Position unter dem Text.
        static int AddText(Form f, string text)
        {
            var px = TextRenderer.MeasureText(text, f.Font, new Size(Dpi.S(TextWidth), 0), TextFormatFlags.WordBreak);
            int height = Dpi.Logical(px.Height) + 4;
            f.Controls.Add(new Label
            {
                Text = text, Location = new Point(18, 18), AutoSize = false,
                Size = new Size(TextWidth, height)
            });
            return 18 + height;
        }

        // Buttons rechtsbündig unten anordnen und Fensterhöhe setzen
        static void AddButtons(Form f, int y, params ModernButton[] buttons)
        {
            int x = Width - 16;
            for (int i = buttons.Length - 1; i >= 0; i--)
            {
                var b = buttons[i];
                b.Width = Math.Max(98, Dpi.Logical(TextRenderer.MeasureText(b.Text, f.Font).Width) + 28);
                x -= b.Width;
                b.Location = new Point(x, y);
                x -= 8;
                f.Controls.Add(b);
            }
            f.ClientSize = new Size(Width, y + 32 + 16);
        }

        public static string Prompt(IWin32Window owner, string title, string text, string value)
        {
            using (var f = NewDialog(title))
            {
                int y = AddText(f, text) + 6;
                var tb = new ModernTextBox { Location = new Point(16, y), Width = Width - 32, Text = value ?? "" };
                f.Controls.Add(tb);
                var ok = new ModernButton { Text = L.T("common.ok"), Primary = true, DialogResult = DialogResult.OK };
                var cancel = new ModernButton { Text = L.T("common.cancel"), DialogResult = DialogResult.Cancel };
                AddButtons(f, y + tb.Height + 16, ok, cancel);
                f.AcceptButton = ok;
                f.CancelButton = cancel;
                f.Shown += (s, e) => { tb.Box.Focus(); tb.Box.SelectAll(); };
                if (f.ShowDialog(owner) != DialogResult.OK) return null;
                string result = tb.Text.Trim();
                return result.Length == 0 ? null : result;
            }
        }

        public static bool Ask(IWin32Window owner, string title, string text, string yes, string no)
        {
            using (var f = NewDialog(title))
            {
                int y = AddText(f, text) + 14;
                var ok = new ModernButton { Text = yes, Primary = true, DialogResult = DialogResult.OK };
                var cancel = new ModernButton { Text = no, DialogResult = DialogResult.Cancel };
                AddButtons(f, y, ok, cancel);
                f.AcceptButton = ok;
                f.CancelButton = cancel;
                f.Shown += (s, e) => cancel.Focus();
                return f.ShowDialog(owner) == DialogResult.OK;
            }
        }

        public static void Info(IWin32Window owner, string title, string text)
        {
            using (var f = NewDialog(title))
            {
                int y = AddText(f, text) + 14;
                var ok = new ModernButton { Text = L.T("common.ok"), Primary = true, DialogResult = DialogResult.OK };
                AddButtons(f, y, ok);
                f.AcceptButton = ok;
                f.CancelButton = ok;
                f.ShowDialog(owner);
            }
        }
    }

    // ======================= Befehlslisten-Editor =======================

    // Rahmen mit abgerundeten Ecken (für die Befehlsliste)
    class RoundFrame : Control
    {
        public RoundFrame()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Palette.PrepareBackground(this, g);
            using (var p = Palette.Round(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), 6))
            {
                using (var b = new SolidBrush(Palette.Surface)) g.FillPath(b, p);
                using (var pen = new Pen(Palette.Border)) g.DrawPath(pen, p);
            }
        }
    }

    // Selbst gezeichnete Befehlsliste (wie die Set-Liste): flackerfrei, Ziehen mit mitlaufender Zeile,
    // Mausrad, Auto-Scroll beim Ziehen am Rand. Griff, Nummer und Titel stehen immer auf der ersten Zeile.
    class CommandListView : ModernControl
    {
        List<Command> items = new List<Command>();
        int selected = -1, hot = -1, scroll;      // scroll in Pixeln
        int pressIndex = -1, dropSlot = -1, pressY, dragY;
        bool dragging;
        public event EventHandler SelectedIndexChanged;
        public event Action<int, int> ItemMoved;  // von, nach (endgültige Position)
        public event Action<int> MoveRequested;   // Alt+↑/↓
        public event Action DeleteRequested;      // Entf

        static int Pad { get { return Dpi.S(3); } }
        static int TitleH { get { return Dpi.S(20); } }
        // Zeilenhöhe je nach Inhalt: einzeilig / mit Gerät bzw. Wert darunter
        static int Height1 { get { return Dpi.S(34); } }
        static int Height2 { get { return Dpi.S(48); } }

        int numberW;   // Breite der größten Nummer ("7." bzw. "12."), beim Zeichnen ermittelt

        static bool TwoLines(Command c) { return !string.IsNullOrEmpty(global::AVTrayController.Commands.Detail(c)); }
        int RowH(int i) { return TwoLines(items[i]) ? Height2 : Height1; }
        int RowTop(int i) { int y = 0; for (int k = 0; k < i; k++) y += RowH(k); return y; }
        int ContentH { get { return RowTop(items.Count); } }
        int ViewH { get { return Height - 2 * Pad; } }
        int MaxScroll { get { return Math.Max(0, ContentH - ViewH); } }

        public int SelectedIndex
        {
            get { return selected; }
            set { selected = value >= 0 && value < items.Count ? value : -1; EnsureVisible(selected); Invalidate(); }
        }

        public void SetItems(List<Command> list, int select)
        {
            items = list;
            hot = -1;
            selected = select >= 0 && select < items.Count ? select : -1;
            scroll = Math.Min(scroll, MaxScroll);
            EnsureVisible(selected);
            Invalidate();
        }

        void EnsureVisible(int i)
        {
            if (i < 0 || i >= items.Count) return;
            int top = RowTop(i), bottom = top + RowH(i);
            if (top < scroll) scroll = top;
            if (bottom > scroll + ViewH) scroll = bottom - ViewH;
            scroll = Math.Max(0, Math.Min(scroll, MaxScroll));
        }

        int IndexAt(int y)
        {
            int cy = y - Pad + scroll, top = 0;
            for (int k = 0; k < items.Count; k++) { int h = RowH(k); if (cy >= top && cy < top + h) return k; top += h; }
            return -1;
        }

        void Select(int i)
        {
            if (i < 0 || i >= items.Count || i == selected) return;
            selected = i;
            EnsureVisible(i);
            Invalidate();
            if (SelectedIndexChanged != null) SelectedIndexChanged(this, EventArgs.Empty);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus();
            int i = IndexAt(e.Y);
            if (e.Button == MouseButtons.Left && i >= 0) { Select(i); pressIndex = i; pressY = e.Y; }
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (pressIndex >= 0 && e.Button == MouseButtons.Left && items.Count > 1)
            {
                if (!dragging && Math.Abs(e.Y - pressY) > SystemInformation.DragSize.Height) { dragging = true; Capture = true; Cursor = Cursors.SizeNS; }
                if (dragging)
                {
                    dragY = Math.Max(0, Math.Min(Height, e.Y));
                    // am oberen/unteren Rand mitscrollen
                    int edge = Dpi.S(18);
                    if (e.Y < edge) scroll = Math.Max(0, scroll - Dpi.S(8));
                    else if (e.Y > Height - edge) scroll = Math.Min(MaxScroll, scroll + Dpi.S(8));
                    // Einfügestelle: vor dem ersten Befehl, dessen Mitte unter der Maus liegt – sonst ans Ende
                    int cy = dragY - Pad + scroll, top = 0, slot = items.Count;
                    for (int k = 0; k < items.Count; k++) { int h = RowH(k); if (cy < top + h / 2) { slot = k; break; } top += h; }
                    dropSlot = slot;
                    Invalidate();
                    base.OnMouseMove(e);
                    return;
                }
            }
            int hh = IndexAt(e.Y);
            if (hh != hot) { hot = hh; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (dragging)
            {
                int from = pressIndex, to = dropSlot;
                EndDrag();
                if (to > from) to--;
                if (from >= 0 && to >= 0 && to != from && ItemMoved != null) ItemMoved(from, to);
            }
            pressIndex = -1;
            base.OnMouseUp(e);
        }

        protected override void OnMouseCaptureChanged(EventArgs e) { if (dragging && !Capture) EndDrag(); base.OnMouseCaptureChanged(e); }

        void EndDrag() { dragging = false; dropSlot = -1; if (Capture) Capture = false; Cursor = Cursors.Default; Invalidate(); }

        protected override void OnMouseLeave(EventArgs e) { hot = -1; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            scroll = Math.Max(0, Math.Min(MaxScroll, scroll - Math.Sign(e.Delta) * Dpi.S(40)));
            Invalidate();
            base.OnMouseWheel(e);
        }

        protected override bool IsInputKey(Keys k)
        {
            var kc = k & Keys.KeyCode;
            return kc == Keys.Up || kc == Keys.Down || kc == Keys.Home || kc == Keys.End || base.IsInputKey(k);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            int d = e.KeyCode == Keys.Up ? -1 : e.KeyCode == Keys.Down ? 1 : 0;
            if (d != 0)
            {
                if (e.Alt) { if (MoveRequested != null) MoveRequested(d); }
                else Select(Math.Max(0, selected + d));
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Home) { Select(0); e.Handled = true; }
            else if (e.KeyCode == Keys.End) { Select(items.Count - 1); e.Handled = true; }
            else if (e.KeyCode == Keys.Delete && DeleteRequested != null) { DeleteRequested(); e.Handled = true; }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Palette.Surface);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            float u = Dpi.F;
            bool bar = MaxScroll > 0;
            int rowW = Width - (bar ? Dpi.S(10) : 0);
            // Titel-Einzug nach der breitesten Nummer der Liste: nah an "1."–"9.", ab 10 Befehlen für alle etwas weiter rechts
            // gemessen wie gezeichnet (mit dem üblichen Innenabstand von TextRenderer)
            numberW = TextRenderer.MeasureText(g, items.Count + ".", Font, Size.Empty, TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width;
            using (var small = new Font(Font.FontFamily, Font.Size - 0.75f))
            {
                int y = Pad - scroll;
                for (int i = 0; i < items.Count; i++)
                {
                    int h = RowH(i);
                    if (y + h >= 0 && y < Height)
                        DrawRow(g, small, i, new Rectangle(0, y, rowW, h), false);
                    y += h;
                }
                if (dragging && pressIndex >= 0)
                {
                    // Einfügestelle als waagerechter Akzentstrich, gezogene Zeile folgt der Maus
                    float ly = Pad - scroll + (dropSlot < items.Count ? RowTop(dropSlot) : ContentH);
                    ly = Math.Max(Pad, Math.Min(Height - Pad, ly));
                    using (var p = Palette.Round(new RectangleF(4 * u, ly - 1.5f * u, rowW - 8 * u, 3 * u), 1.5f * u))
                    using (var b = new SolidBrush(Palette.Accent)) g.FillPath(b, p);
                    int gh = RowH(pressIndex);
                    DrawRow(g, small, pressIndex, new Rectangle(0, dragY - gh / 2, rowW, gh), true);
                }
            }
            if (bar)
            {
                // schmale Scrollleiste im Stil der übrigen Elemente
                int view = ViewH, thumbH = Math.Max(Dpi.S(24), view * view / Math.Max(1, ContentH));
                float ty = Pad + (view - thumbH) * (float)scroll / MaxScroll;
                using (var p = Palette.Round(new RectangleF(Width - Dpi.S(6), ty, 3 * u, thumbH), 1.5f * u))
                using (var b = new SolidBrush(Color.FromArgb(140, Palette.ForeDim))) g.FillPath(b, p);
            }
        }

        void DrawRow(Graphics g, Font small, int i, Rectangle r, bool ghost)
        {
            float u = Dpi.F;
            var c = items[i];
            bool two = TwoLines(c);
            // erste Zeile: einzeilig mittig, zweizeilig oben – Griff, Nummer, Titel und Auswahlstrich richten sich danach
            int titleTop = two ? r.Y + Dpi.S(5) : r.Y + (r.Height - TitleH) / 2;
            float firstCenter = titleTop + TitleH / 2f;
            bool lifted = dragging && !ghost && i == pressIndex;
            // Abstände exakt wie in der Set-Liste: Die Befehlsliste sitzt 3 px weiter innen (eigener Rahmen, Abstand 4
            // statt 1), daher hier jeweils 3 px weniger – Hinterlegung, Strich, Griff und Text liegen auf denselben Linien
            var bg = new RectangleF(r.X, r.Y + 2 * u, r.Width, r.Height - 4 * u);
            if (ghost)
                using (var p = Palette.Round(bg, 4 * u))
                {
                    using (var b = new SolidBrush(Color.FromArgb(235, Palette.SurfaceHover))) g.FillPath(b, p);
                    using (var pen = new Pen(Palette.Accent, 1.5f * u)) g.DrawPath(pen, p);
                }
            else if (i == selected || (i == hot && !dragging))
                using (var p = Palette.Round(bg, 4 * u))
                using (var b = new SolidBrush(Palette.SurfaceHover)) g.FillPath(b, p);
            if (i == selected && !ghost)
            {
                float bh = 14 * u;
                using (var p = Palette.Round(new RectangleF(r.X + 5 * u, firstCenter - bh / 2, 3 * u, bh), 1.5f * u))
                using (var b = new SolidBrush(Palette.Accent)) g.FillPath(b, p);
            }
            Color fore = lifted ? Palette.Disabled : Palette.Fore, dim = lifted ? Palette.Disabled : Palette.ForeDim;
            SetList.DrawGrip(g, new Rectangle(r.X - Dpi.S(3), (int)Math.Round(firstCenter) - Dpi.S(16), Dpi.S(30), Dpi.S(32)), dim);   // DrawGrip rückt selbst 3 px weiter ein
            var flags = TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
            // Nummer beginnt auf der Textlinie der Set-Liste; gleiche Textoptionen wie der Titel (sonst 1 px tiefer)
            // Nummer in Textfarbe wie der Titel (Andi); Feld genau so breit wie die größte Nummer – nie abgeschnitten
            TextRenderer.DrawText(g, (i + 1) + ".", Font, new Rectangle(r.X + Dpi.S(31), titleTop, numberW, TitleH), fore,
                TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter);
            // Titel direkt dahinter: Innenabstände von Nummer und Titel ergeben zusammen gut 6 px Luft
            int x = r.X + Dpi.S(31) + numberW, w = r.Right - Dpi.S(6) - x;
            TextRenderer.DrawText(g, global::AVTrayController.Commands.Title(c), Font, new Rectangle(x, titleTop, w, TitleH), fore,
                flags | TextFormatFlags.VerticalCenter);
            if (two)
                TextRenderer.DrawText(g, global::AVTrayController.Commands.Detail(c), small, new Rectangle(x, titleTop + TitleH, w, Dpi.S(18)), dim,
                    flags | TextFormatFlags.Top);
        }
    }

    class CommandListEditor : Control
    {
        readonly RoundFrame frame;
        readonly CommandListView list;
        readonly Label empty;
        readonly ModernButton btnAdd, btnRemove;
        List<Command> cmds = new List<Command>();
        public event EventHandler Changed;
        public string ExcludeSet;   // Set, das gerade bearbeitet wird (nicht sich selbst aufrufen)
        public bool AllowSetNext = true;   // "Zum nächsten Set wechseln" anbieten (nur bei Klicks/Tastenkürzel sinnvoll)

        // Aufbau wie die Set-Liste: Liste links, Buttons rechts in einer Spalte (ButtonWidth breit)
        public const int ButtonWidth = 150;
        int nextButtonY;

        public CommandListEditor(int width, int listHeight)
        {
            Size = new Size(width, listHeight);
            int lw = width - ButtonWidth - 8;

            frame = new RoundFrame { Location = new Point(0, 0), Size = new Size(lw, listHeight) };
            list = new CommandListView { Location = new Point(4, 4), Size = new Size(lw - 8, listHeight - 8) };
            empty = new Label
            {
                Text = L.T("editor.empty"), AutoSize = false,
                TextAlign = ContentAlignment.MiddleCenter, Location = list.Location, Size = list.Size
            };
            frame.Controls.Add(list);
            frame.Controls.Add(empty);
            Controls.Add(frame);

            btnAdd = new ModernButton { Text = L.T("editor.add") };   // farbig nur Bestätigen/Speichern
            btnRemove = new ModernButton { Text = L.T("editor.remove") };
            AddSideButton(btnAdd);
            AddSideButton(btnRemove);

            btnAdd.Click += (s, e) => ShowAddMenu();
            btnRemove.Click += (s, e) => RemoveSelected();
            list.SelectedIndexChanged += (s, e) => UpdateButtons();
            list.ItemMoved += (from, to) =>
            {
                var c = cmds[from];
                cmds.RemoveAt(from);
                cmds.Insert(to, c);
                Rebuild(to);
                Fire();
            };
            list.MoveRequested += d => MoveSelected(d);
            list.DeleteRequested += () => RemoveSelected();

            Rebuild(-1);
        }

        public List<Command> Commands
        {
            get { return global::AVTrayController.Commands.CloneList(cmds); }
            set { cmds = value == null ? new List<Command>() : global::AVTrayController.Commands.CloneList(value); Rebuild(-1); }
        }

        // weiterer Button in der rechten Spalte, unter den vorhandenen (z. B. "Zustand übernehmen", "Testen")
        public void AddSideButton(ModernButton b)
        {
            b.Location = new Point(Width - ButtonWidth, nextButtonY);
            b.Width = ButtonWidth;
            Controls.Add(b);
            nextButtonY += 40;
        }

        // Button unten in der rechten Spalte, bündig mit der Unterkante der Liste (slot 0 = ganz unten)
        public void AddSideButtonAtBottom(ModernButton b, int slot)
        {
            b.Location = new Point(Width - ButtonWidth, Height - 32 - slot * 40);
            b.Width = ButtonWidth;
            Controls.Add(b);
        }

        // alle Befehle durch neue ersetzen (z. B. aktuellen Zustand übernehmen)
        public void ReplaceAll(IEnumerable<Command> items)
        {
            cmds = new List<Command>(items);
            Rebuild(cmds.Count > 0 ? 0 : -1);
            Fire();
        }

        public void AddRange(IEnumerable<Command> items)
        {
            foreach (var c in items) cmds.Add(c);
            Rebuild(cmds.Count - 1);
            Fire();
        }

        void Add(Command c)
        {
            int at = list.SelectedIndex >= 0 ? list.SelectedIndex + 1 : cmds.Count;
            cmds.Insert(at, c);
            Rebuild(at);
            Fire();
        }

        void RemoveSelected()
        {
            int i = list.SelectedIndex;
            if (i < 0) return;
            cmds.RemoveAt(i);
            Rebuild(Math.Min(i, cmds.Count - 1));
            Fire();
        }

        void MoveSelected(int delta)
        {
            int i = list.SelectedIndex, j = i + delta;
            if (i < 0 || j < 0 || j >= cmds.Count) return;
            var tmp = cmds[i];
            cmds[i] = cmds[j];
            cmds[j] = tmp;
            Rebuild(j);
            Fire();
        }

        void Fire() { if (Changed != null) Changed(this, EventArgs.Empty); }

        void Rebuild(int select)
        {
            list.SetItems(cmds, select);
            empty.Visible = cmds.Count == 0;
            list.Visible = cmds.Count > 0;
            UpdateButtons();
        }

        void UpdateButtons()
        {
            int i = list.SelectedIndex;
            btnAdd.Enabled = Enabled;
            btnRemove.Enabled = Enabled && i >= 0;
            btnAdd.Invalidate();
            btnRemove.Invalidate();
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            UpdateButtons();
            base.OnEnabledChanged(e);
        }

        public void ApplyTheme()
        {
            empty.BackColor = Palette.Surface;
            empty.ForeColor = Palette.ForeDim;
            list.Invalidate();
            frame.Invalidate();
            foreach (Control c in Controls) c.Invalidate();
        }

        // ---------- Menü "+ Befehl" ----------

        void ShowAddMenu()
        {
            var menu = new ContextMenuStrip();
            Theme.StyleDropDown(menu);

            var all = Sub(menu.Items, L.T(Settings.CameraControl ? "add.all" : "add.allNoCam"));
            Item(all, L.T("add.all.off"), global::AVTrayController.Commands.AllOff);
            Item(all, L.T("add.all.on"), global::AVTrayController.Commands.AllOn);
            Item(all, L.T("add.all.toggle"), global::AVTrayController.Commands.AllToggle);

            if (Settings.CameraControl)   // ohne Kamerasteuerung keine Kamera-Befehle anbieten
            {
                var cam = Sub(menu.Items, L.T("add.cam"));
                Item(cam, L.T("add.cam.off"), global::AVTrayController.Commands.CamOff);
                Item(cam, L.T("add.cam.on"), global::AVTrayController.Commands.CamOn);
                Item(cam, L.T("add.cam.toggle"), global::AVTrayController.Commands.CamToggle);
                Item(cam, L.T("add.cam.next"), global::AVTrayController.Commands.CamNext);
                Item(cam, L.T("add.cam.enabledevices"), global::AVTrayController.Commands.CamEnableDevices);
                var cams = Cameras.List();
                if (cams.Count > 0)
                {
                    cam.Add(new ToolStripSeparator());
                    var camNames = DeviceNames.Short(cams.ConvertAll(x => x.Name));
                    for (int i = 0; i < cams.Count; i++)
                    {
                        var cc = cams[i];
                        var ci = cam.Add(L.T("add.use", Esc(camNames[i])), null,
                            (s, e) => Add(new Command(global::AVTrayController.Commands.CamUse, cc.Id, cc.Name)));
                        if (camNames[i] != cc.Name) ci.ToolTipText = cc.Name;
                    }
                }
            }

            var snd = Sub(menu.Items, L.T("add.sound"));
            Item(snd, L.T("add.muteAll"), global::AVTrayController.Commands.SoundMute);
            Item(snd, L.T("add.unmuteAll"), global::AVTrayController.Commands.SoundUnmute);
            Item(snd, L.T("add.toggleMute"), global::AVTrayController.Commands.SoundToggle);
            Item(snd, L.T("add.playback.next"), global::AVTrayController.Commands.PlaybackNext);
            snd.Add(L.T("add.setVolume"), null, (s, e) => AskVolume(global::AVTrayController.Commands.PlaybackVolume));
            DeviceItems(snd, EDataFlow.eRender, global::AVTrayController.Commands.PlaybackUse);

            var mic = Sub(menu.Items, L.T("add.mic"));
            Item(mic, L.T("add.muteAll"), global::AVTrayController.Commands.MicMute);
            Item(mic, L.T("add.unmuteAll"), global::AVTrayController.Commands.MicUnmute);
            Item(mic, L.T("add.toggleMute"), global::AVTrayController.Commands.MicToggle);
            Item(mic, L.T("add.mic.next"), global::AVTrayController.Commands.MicNext);
            mic.Add(L.T("add.setVolume"), null, (s, e) => AskVolume(global::AVTrayController.Commands.MicVolume));
            DeviceItems(mic, EDataFlow.eCapture, global::AVTrayController.Commands.MicUse);

            var profiles = Profiles.Load().FindAll(p => p.Name != ExcludeSet);
            if (AllowSetNext || profiles.Count > 0)
            {
                var sets = Sub(menu.Items, L.T("add.sets"));
                if (AllowSetNext) Item(sets, L.T("add.set.next"), global::AVTrayController.Commands.SetNext);
                if (AllowSetNext && profiles.Count > 0) sets.Add(new ToolStripSeparator());
                foreach (var prof in profiles)
                {
                    var name = prof.Name;
                    sets.Add(L.T("add.set.run", Esc(name)), null,
                        (s, e) => Add(new Command(global::AVTrayController.Commands.SetRun, name, "")));
                }
            }

            // ohne Untermenü am Ende: "Kameras + Mikrofone umschalten" (vorletzter), "Panel öffnen"
            if (Settings.CameraControl)
                menu.Items.Add(L.T("add.privacy"), null,
                    (s, e) => Add(new Command(global::AVTrayController.Commands.PrivacyToggle)));
            menu.Items.Add(L.T("add.panel"), null, (s, e) => Add(new Command(global::AVTrayController.Commands.PanelOpen)));

            menu.Closed += (s, e) => BeginInvoke((Action)(() => menu.Dispose()));
            menu.Show(btnAdd, new Point(0, btnAdd.Height + 2));
        }

        static string Esc(string t) { return t.Replace("&", "&&"); }

        static ToolStripItemCollection Sub(ToolStripItemCollection parent, string text)
        {
            var it = new ToolStripMenuItem(text);
            Theme.StyleDropDown(it.DropDown);
            it.DropDown.ShowItemToolTips = true;   // volle Gerätenamen
            parent.Add(it);
            return it.DropDownItems;
        }

        void Item(ToolStripItemCollection items, string text, string type)
        {
            items.Add(text, null, (s, e) => Add(new Command(type)));
        }

        void DeviceItems(ToolStripItemCollection items, EDataFlow flow, string type)
        {
            var devices = Audio.List(flow);
            if (devices.Count == 0) return;
            items.Add(new ToolStripSeparator());
            var shown = DeviceNames.Short(devices.ConvertAll(x => x.Name));   // ohne Windows-Zusatz, voller Name als Tooltip
            for (int i = 0; i < devices.Count; i++)
            {
                var dev = devices[i];
                var it = items.Add(L.T("add.use", Esc(shown[i])), null, (s, e) => Add(new Command(type, dev.Id, dev.Name)));
                if (shown[i] != dev.Name) it.ToolTipText = dev.Name;
            }
        }

        void AskVolume(string type)
        {
            string text = Dialogs.Prompt(FindForm(), L.T("volume.title"), L.T("volume.prompt"), "50");
            int v;
            if (text == null || !int.TryParse(text.Replace("%", "").Trim(), out v)) return;
            Add(new Command(type, Math.Max(0, Math.Min(100, v)).ToString(), ""));
        }
    }

    // ======================= Klicks & Tastenkürzel =======================

    // Dialog zum Bearbeiten einer Befehlsliste (für Linksklick, Doppelklick, Tastenkürzel)
    class CommandListDialog : ModernForm
    {
        const int W = 520;
        readonly CommandListEditor editor;

        CommandListDialog(string title, List<Command> cmds)
        {
            Text = title;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(W, 364);

            Controls.Add(new Label { Text = L.T("settings.commands"), Location = new Point(16, 16), AutoSize = true });
            editor = new CommandListEditor(W - 32, 260) { Location = new Point(16, 40), Commands = cmds };
            Controls.Add(editor);

            var cancel = new ModernButton { Text = L.T("common.cancel"), DialogResult = DialogResult.Cancel, Location = new Point(W - 16 - 110 - 8 - 110, 316), Width = 110 };
            var save = new ModernButton { Text = L.T("common.save"), Primary = true, DialogResult = DialogResult.OK, Location = new Point(W - 16 - 110, 316), Width = 110 };
            Controls.Add(cancel);
            Controls.Add(save);
            AcceptButton = save;
            CancelButton = cancel;
        }

        // Rückgabe: neue Liste oder null (abgebrochen)
        public static List<Command> Edit(IWin32Window owner, string title, List<Command> cmds)
        {
            using (var d = new CommandListDialog(title, cmds))
                return d.ShowDialog(owner) == DialogResult.OK ? d.editor.Commands : null;
        }
    }

    // Feine Trennlinie zwischen Gruppen in den Einstellungen (1 Bildpixel, Rahmenfarbe)
    class SeparatorLine : Control
    {
        public SeparatorLine()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            TabStop = false;
            Height = 1;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent != null ? Parent.BackColor : Palette.Window);
            using (var b = new SolidBrush(Palette.Border)) e.Graphics.FillRectangle(b, 0, 0, Width, 1);
        }
    }

    // Vorschau eines Tray-Symbols in Originalgröße (16 px logisch), passend zur hellen/dunklen Darstellung des Fensters
    class TrayIconPreview : Control
    {
        public string Kind = TrayIcons.App;

        public TrayIconPreview()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Palette.PrepareBackground(this, g);
            int size = Dpi.S(16);
            using (var bmp = IconRenderer.Render(Kind, true, false, Palette.Dark, size))
            {
                if (Enabled) g.DrawImageUnscaled(bmp, (Width - size) / 2, (Height - size) / 2);
                else
                    using (var ia = new System.Drawing.Imaging.ImageAttributes())
                    {
                        // deaktiviert: blass
                        ia.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix { Matrix33 = 0.3f });
                        g.DrawImage(bmp, new Rectangle((Width - size) / 2, (Height - size) / 2, size, size), 0, 0, size, size, GraphicsUnit.Pixel, ia);
                    }
            }
        }
    }

    class SettingsForm : ModernForm
    {
        const int W = 560, Col = (W - 48) / 2, Col2 = 16 + Col + 16;
        readonly List<KeyValuePair<string, string>> languages;
        readonly Panel pageGeneral, pageIcons, pageMessages;
        readonly SetsPage pageSets;
        // Kamera-Zeile auf "Taskleiste": ausgegraut, wenn die Kamerasteuerung aus ist
        readonly List<Control> camRow = new List<Control>();
        readonly List<Label> camLabels = new List<Label>();
        readonly ModernButton tabGeneral, tabIcons, tabMessages, tabSets;
        // „… zurücksetzen“ für den offenen Reiter, links neben „Schließen“ (wie beim Desktop-Werfer); bei „Sets“ ausgeblendet
        readonly ModernButton resetButton;
        static readonly string[] ResetKeys = { "settings.reset.general", "settings.reset.icons", "settings.reset.messages" };
        public int Page { get; private set; }
        Action refreshMessageColors;   // Auswahl "Farben" auf der Seite Meldungen hängt vom Symbolstil ab
        readonly Font bold;

        // onLanguageChanged: nach Sprachwechsel; onStyleChanged: Rechtsklick-Stil geändert;
        // toggleAdmin/adminEnabled: Admin-Autostart; onIconsChanged: Tray-Symbole oder deren Stil geändert;
        // previewOverlay: Beispiel-Statusmeldung nach Änderung der Meldungs-Optionen; runProfile: Set testen
        public SettingsForm(Action onLanguageChanged, Action onStyleChanged, Action toggleAdmin, Func<bool> adminEnabled, Action onIconsChanged,
                            Action previewOverlay, Action<Profile> runProfile, Action onHotkeyChanged, Action<int> resetPage)
        {
            Text = L.T("settings.title");
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            bold = new Font(Font.FontFamily, 10.5f, FontStyle.Bold);

            // Seitenumschalter: Allgemein · Taskleiste · Meldungen · Sets
            const int TabW = (W - 32 - 3 * 8) / 4;
            tabGeneral = new ModernButton { Text = L.T("settings.tab.general"), Location = new Point(16, 16), Width = TabW };
            tabIcons = new ModernButton { Text = L.T("settings.tab.icons"), Location = new Point(16 + (TabW + 8), 16), Width = TabW };
            tabMessages = new ModernButton { Text = L.T("settings.tab.messages"), Location = new Point(16 + 2 * (TabW + 8), 16), Width = TabW };
            tabSets = new ModernButton { Text = L.T("settings.tab.sets"), Location = new Point(W - 16 - TabW, 16), Width = TabW };
            Controls.Add(tabGeneral);
            Controls.Add(tabIcons);
            Controls.Add(tabMessages);
            Controls.Add(tabSets);
            pageGeneral = new Panel { Location = new Point(0, 64), Width = W };
            pageIcons = new Panel { Location = new Point(0, 64), Width = W };
            pageMessages = new Panel { Location = new Point(0, 64), Width = W };
            Controls.Add(pageGeneral);
            Controls.Add(pageIcons);
            Controls.Add(pageMessages);

            // ---------- Seite "Allgemein": Sprache, Darstellung, Start, Tastenkürzel, Kameras ----------
            var p = pageGeneral;
            p.Controls.Add(Header(L.T("settings.language"), 16, 8));
            var language = new ModernDropDown { Location = new Point(16, 36), Width = Col };
            languages = L.Available();
            languages.Insert(0, new KeyValuePair<string, string>(L.Auto, L.T("settings.language.auto")));
            string setting = L.Setting;
            language.SetItems(languages.ConvertAll(x => x.Value), Math.Max(0, languages.FindIndex(x => x.Key == setting)));
            p.Controls.Add(language);

            p.Controls.Add(Header(L.T("settings.theme"), Col2, 8));
            var themeModes = new[] { Theme.ModeSystem, Theme.ModeLight, Theme.ModeDark };
            var theme = new ModernDropDown { Location = new Point(Col2, 36), Width = Col };
            theme.SetItems(new[] { L.T("settings.theme.system"), L.T("settings.theme.light"), L.T("settings.theme.dark") },
                Math.Max(0, Array.IndexOf(themeModes, Theme.Mode)));
            p.Controls.Add(theme);

            // Tastenkürzel: löst beliebige Befehle aus (nicht nur Sets) – daher hier und nicht bei den Sets
            int gy = 100;
            Separator(p, gy - 12);
            // links an/aus, rechts die Tastenkombination (anklicken und drücken); darunter, was es auslöst
            p.Controls.Add(Header(L.T("settings.hotkey"), 16, gy));
            var hkOn = new ToggleSwitch { Text = L.T("settings.hotkey.use"), Checked = HotkeySetting.Enabled, Location = new Point(16, gy + 30), Width = Col };
            var hkBox = new HotkeyBox { Location = new Point(Col2, gy + 28), Width = Col, Enabled = HotkeySetting.Enabled };
            uint hkMods, hkVk;
            HotkeySetting.Get(out hkMods, out hkVk);
            hkBox.SetKeys(hkMods, hkVk);
            new ToolTip().SetToolTip(hkBox, L.T("settings.hotkey.tip"));
            p.Controls.Add(hkOn);
            p.Controls.Add(hkBox);
            gy = AddBindingRow(p, Bindings.Hotkey, L.T("settings.hotkey.commands"), gy + 72);
            // von einem anderen Programm schon belegt (Windows hat die Anmeldung abgelehnt)
            var hkTaken = new Label { Tag = "dim", AutoSize = false, UseMnemonic = false, Location = new Point(16, gy - 8), Size = new Size(W - 32, 20) };
            p.Controls.Add(hkTaken);
            Action hkStatus = () => hkTaken.Text = HotkeySetting.Enabled && HotkeyWindow.Taken ? L.T("tray.hotkeyTaken", HotkeySetting.Current) : "";
            hkStatus();
            hkOn.CheckedChanged += (s, e) =>
            {
                HotkeySetting.Enabled = hkOn.Checked;
                hkBox.Enabled = hkOn.Checked;
                if (onHotkeyChanged != null) onHotkeyChanged();
                hkStatus();
            };
            hkBox.Changed += (s, e) =>
            {
                HotkeySetting.Set(hkBox.Mods, hkBox.Vk);
                if (onHotkeyChanged != null) onHotkeyChanged();
                hkStatus();
            };
            gy += 22;

            // Start direkt über den Kameras – der Admin-Start dort ersetzt den normalen Autostart
            Separator(p, gy - 10);
            p.Controls.Add(Header(L.T("settings.startup"), 16, gy));
            var auto = new ToggleSwitch { Text = L.T("menu.autostart"), Checked = Autostart.Enabled, Location = new Point(16, gy + 30), Width = W - 32 };
            p.Controls.Add(auto);
            gy += 80;

            // Kameras: Steuerung an/aus (braucht Admin-Rechte); Admin-Start gehört nur hierher
            Separator(p, gy - 10);
            p.Controls.Add(Header(L.T("settings.cameras"), 16, gy));
            // Steuerung an/aus, direkt darunter (eingerückt auf Höhe des Schaltertexts) was "aus" bedeutet;
            // dann Admin-Start mit Zustand als Abzeichen rechts: läuft diese Instanz gerade mit Admin-Rechten?
            var camControl = new ToggleSwitch { Text = L.T("settings.cameras.control"), Checked = Settings.CameraControl, Location = new Point(16, gy + 30), Width = W - 32 };
            p.Controls.Add(camControl);
            gy = AddHint(p, L.T("settings.cameras.hint"), gy + 56, 16 + 54) + 12;
            const int BadgeW = 190;
            var admin = new ToggleSwitch { Text = L.T("settings.cameras.admin"), Checked = adminEnabled(), Location = new Point(16, gy), Width = W - 32 - BadgeW - 8 };
            p.Controls.Add(admin);
            bool elevated = Elevation.IsElevated;
            var badge = new StatusBadge
            {
                Text = L.T(elevated ? "settings.cameras.badgeAdmin" : "settings.cameras.badgeNoAdmin"),
                Dot = elevated ? Color.FromArgb(46, 160, 67) : Color.FromArgb(230, 140, 20),
                Location = new Point(W - 16 - BadgeW, gy - 2), Size = new Size(BadgeW, 28)
            };
            p.Controls.Add(badge);
            new ToolTip().SetToolTip(badge, L.T(elevated ? "settings.cameras.elevated" : "settings.cameras.notElevated") +
                (AdminAutostart.RelaunchProblem != null ? "\n" + AdminAutostart.RelaunchProblem : ""));
            gy = AddHint(p, L.T("settings.cameras.adminHint"), gy + 26, 16 + 54);
            p.Height = gy + 16;

            // ---------- Seite "Taskleiste": Symbole + Linksklick, Rechtsklick, Geräteauswahl, Symbolstil, Live-Punkt ----------
            p = pageIcons;
            p.Controls.Add(Header(L.T("settings.icons"), 16, 8));
            int y = 40;
            var enabled = TrayIcons.Enabled;
            var switches = new Dictionary<string, ToggleSwitch>();
            // Spalten: [Schalter] [Tray-Symbol] [Name] [Belegung] [Linksklick…]; Namensspalte so breit wie der längste Name
            const int IconX = 16 + 50, NameX = IconX + 28;
            int nameW = 0;
            foreach (var kind in TrayIcons.All)
                nameW = Math.Max(nameW, Dpi.Logical(TextRenderer.MeasureText(IconName(kind), Font).Width));
            int summaryX = NameX + nameW + 16;
            foreach (var kind in TrayIcons.All)
            {
                string k = kind;
                string name = IconName(kind);
                ToggleSwitch sw = null;
                if (kind != TrayIcons.App)   // App-Symbol ist immer sichtbar: kein Schalter
                {
                    sw = new ToggleSwitch { Text = "", Checked = enabled.Contains(kind), Location = new Point(16, y + 4), Width = 46 };
                    switches[kind] = sw;
                    p.Controls.Add(sw);
                }
                // so sieht das Symbol in der Taskleiste aus
                p.Controls.Add(new TrayIconPreview { Kind = kind, Location = new Point(IconX, y + 4), Size = new Size(24, 24) });
                var preview = (TrayIconPreview)p.Controls[p.Controls.Count - 1];
                var nameLabel = new Label { Text = name, AutoSize = false, UseMnemonic = false, TextAlign = ContentAlignment.MiddleLeft, Location = new Point(NameX, y), Size = new Size(nameW + 8, 32) };
                if (sw != null)
                {
                    var target = sw;
                    nameLabel.Cursor = Cursors.Hand;
                    nameLabel.Click += (s, e) => { if (target.Enabled) target.Checked = !target.Checked; };   // Klick auf den Namen schaltet mit
                }
                p.Controls.Add(nameLabel);
                var summary = new Label
                {
                    Tag = "dim", AutoSize = false, AutoEllipsis = true, UseMnemonic = false, TextAlign = ContentAlignment.MiddleLeft,
                    Location = new Point(summaryX, y), Size = new Size(Math.Max(60, W - 16 - 140 - 8 - summaryX), 32),
                    Text = Summary(Bindings.Get(TrayIcons.LeftClickTrigger(kind)))
                };
                var edit = new ModernButton { Text = L.T("settings.icons.leftClick"), Location = new Point(W - 16 - 140, y), Width = 140 };
                edit.Click += (s, e) =>
                {
                    var result = CommandListDialog.Edit(this, L.T("settings.leftTitle", name), Bindings.Get(TrayIcons.LeftClickTrigger(k)));
                    if (result == null) return;
                    Bindings.Set(TrayIcons.LeftClickTrigger(k), result);
                    summary.Text = Summary(result);
                };
                p.Controls.Add(summary);
                p.Controls.Add(edit);
                if (kind == TrayIcons.Cam)
                {
                    camRow.AddRange(new Control[] { preview, edit });
                    if (sw != null) camRow.Add(sw);
                    camLabels.Add(nameLabel);
                    camLabels.Add(summary);
                }
                y += 42;
            }
            // Anleitung "Symbole in die Taskleiste holen" (lässt sich dort auch mit "Nicht mehr anzeigen" abschalten)
            var trayHint = new ToggleSwitch { Text = L.T("settings.trayHint"), Checked = !TrayIcons.HintDisabled, Location = new Point(16, y + 4), Width = W - 32 };
            p.Controls.Add(trayHint);
            bool hintSync = false;
            trayHint.CheckedChanged += (s, e) =>
            {
                if (hintSync) return;
                TrayIcons.HintDisabled = !trayHint.Checked;
                if (!trayHint.Checked) return;
                // beim Einschalten die Anleitung gleich zeigen (rechts unten), damit man sieht, worum es geht
                BeginInvoke((Action)(() =>
                {
                    using (var f = new TrayHintForm(true)) f.ShowDialog(this);
                    hintSync = true;
                    trayHint.Checked = !TrayIcons.HintDisabled;   // dort "Nicht mehr anzeigen" angehakt: Schalter wieder aus
                    trayHint.Invalidate();
                    hintSync = false;
                }));
            };
            y = AddHint(p, L.T("settings.trayHint.desc"), y + 36);
            foreach (var kv in switches)
            {
                var sw = kv.Value;
                sw.CheckedChanged += (s, e) =>
                {
                    var list = new List<string>();
                    foreach (var k2 in TrayIcons.Devices) if (switches[k2].Checked) list.Add(k2);
                    TrayIcons.Enabled = list;
                    if (onIconsChanged != null) onIconsChanged();
                };
            }

            y += 16;
            Separator(p, y - 8);
            // Symbolstil/Farbe direkt unter den Symbolen, weil sie genau diese verändern (Andi)
            p.Controls.Add(Header(L.T("settings.iconStyle"), 16, y));
            // Symbolstil: 0 = Windows (schlicht), 1 = farbig, 2 = farbig mit Glanz
            var iconStyle = new ModernDropDown { Location = new Point(16, y + 28), Width = Col };
            iconStyle.SetItems(new[] { L.T("settings.iconStyle.windows"), L.T("settings.iconStyle.flat"), L.T("settings.iconStyle.gloss") },
                TrayIcons.Colored ? 1 + Math.Max(0, Array.IndexOf(TrayIcons.Effects, TrayIcons.Effect)) : 0);
            p.Controls.Add(iconStyle);
            p.Controls.Add(Header(L.T("settings.iconColor"), Col2, y));
            // Farbe: Windows-Akzentfarbe oder eigene Farbe (Farbraster)
            var iconColor = new ColorSwatches { Location = new Point(Col2, y + 30), Custom = TrayIcons.CustomColor, Value = TrayIcons.ColorSetting, Enabled = TrayIcons.Colored };
            p.Controls.Add(iconColor);
            // Symbolfarbe/-stil geändert: Meldungen gehen Ton in Ton mit (auf "Farbe der Tray-Symbole"), außer es ist
            // bewusst "Ampel" gewählt – wer die Akzentfarbe für Meldungen will, stellt sie danach wieder ein (Andi)
            Action followTrayColor = () => { if (Settings.OverlayColors != "traffic") Settings.OverlayColors = "icon"; };
            Action iconsChanged = () =>
            {
                if (onIconsChanged != null) onIconsChanged();
                pageIcons.Invalidate(true);   // Symbol-Vorschau oben neu zeichnen
            };
            iconStyle.SelectedIndexChanged += (s, e) =>
            {
                int i = iconStyle.SelectedIndex;
                TrayIcons.Look = i == 0 ? TrayIcons.LookWindows : TrayIcons.LookColor;
                if (i > 0) TrayIcons.Effect = TrayIcons.Effects[i - 1];
                iconColor.Enabled = i > 0;
                followTrayColor();
                iconsChanged();
            };
            iconColor.ValueChanged += (s, e) =>
            {
                TrayIcons.ColorSetting = iconColor.Value;
                if (iconColor.Custom != null) TrayIcons.CustomColor = iconColor.Custom;
                followTrayColor();
                iconsChanged();
            };
            y += 116;

            Separator(p, y - 10);
            // Rechtsklick öffnet: Panel oder Menü (Auswahlknöpfe); darunter die Geräteauswahl je Ansicht, beschriftet
            // (nebeneinander in einer Tabelle war nicht zu verstehen, dass die Felder je Zeile etwas anderes bedeuten)
            p.Controls.Add(Header(L.T("settings.style"), 16, y));
            // je Ansicht eine Spalte: oben der Auswahlknopf, darunter ihre Geräteauswahl (Andis Entwurf)
            var rbPanel = new ModernRadio { Text = L.T("settings.style.panel"), Location = new Point(16, y + 26), Width = Col, Checked = TrayStyle.Current != TrayStyle.Menu };
            var rbMenu = new ModernRadio { Text = L.T("settings.style.menu"), Location = new Point(Col2, y + 26), Width = Col, Checked = TrayStyle.Current == TrayStyle.Menu };
            p.Controls.Add(SubLabel(L.T("settings.devices.panel"), 16, y + 68));
            p.Controls.Add(SubLabel(L.T("settings.devices.menu"), Col2, y + 68));
            var devPanel = new ModernDropDown { Location = new Point(16, y + 90), Width = Col };
            var devMenu = new ModernDropDown { Location = new Point(Col2, y + 90), Width = Col };
            var devItems = new[] { L.T("settings.devices.list"), L.T("settings.devices.dropdown") };
            devPanel.SetItems(devItems, Settings.DeviceListsPanel ? 0 : 1);
            devMenu.SetItems(devItems, Settings.DeviceListsMenu ? 0 : 1);
            p.Controls.AddRange(new Control[] { rbPanel, rbMenu, devPanel, devMenu });
            devPanel.SelectedIndexChanged += (s, e) => Settings.DeviceListsPanel = devPanel.SelectedIndex == 0;
            devMenu.SelectedIndexChanged += (s, e) => Settings.DeviceListsMenu = devMenu.SelectedIndex == 0;
            Action<string> setStyle = st =>
            {
                rbPanel.Checked = st == TrayStyle.Panel;
                rbMenu.Checked = st == TrayStyle.Menu;
                if (TrayStyle.Current == st) return;
                TrayStyle.Current = st;
                if (onStyleChanged != null) onStyleChanged();
            };
            rbPanel.CheckedChanged += (s, e) => { if (rbPanel.Checked) setStyle(TrayStyle.Panel); };
            rbMenu.CheckedChanged += (s, e) => { if (rbMenu.Checked) setStyle(TrayStyle.Menu); };
            y += 142;
            Separator(p, y - 10);
            p.Controls.Add(Header(L.T("settings.live"), 16, y));
            var live = new ToggleSwitch { Text = L.T("settings.live.text"), Checked = TrayIcons.LiveWarning, Location = new Point(16, y + 30), Width = W - 32 };
            p.Controls.Add(live);
            live.CheckedChanged += (s, e) => { TrayIcons.LiveWarning = live.Checked; if (onIconsChanged != null) onIconsChanged(); };
            y = AddHint(p, L.T("settings.live.hint"), y + 66);
            p.Height = y + 8;

            // ---------- Seite "Meldungen": Statusmeldungen, Meldung bei Nutzungsbeginn, Ton bei Lautstärke ----------
            p = pageMessages;
            gy = 8;
            p.Controls.Add(Header(L.T("settings.messages"), 16, gy));
            var overlay = new ToggleSwitch { Text = L.T("settings.overlay"), Checked = Settings.ShowOverlay, Location = new Point(16, gy + 30), Width = W - 32 };
            p.Controls.Add(overlay);
            gy += 66;
            // links: Position als kleiner Bildschirm mit 3×3 Feldern; rechts untereinander Größe und Anzeigedauer
            p.Controls.Add(SubLabel(L.T("settings.overlay.position"), 16, gy));
            var position = new PositionPicker { Location = new Point(16, gy + 22), Size = new Size(Col, 102), Value = Settings.OverlayPosition };
            p.Controls.Add(SubLabel(L.T("settings.overlay.size"), Col2, gy));
            var overlaySize = new ModernDropDown { Location = new Point(Col2, gy + 22), Width = Col };
            overlaySize.SetItems(Array.ConvertAll(Settings.OverlaySizes, k => L.T("settings.overlay.size." + k)),
                Math.Max(0, Array.IndexOf(Settings.OverlaySizes, Settings.OverlaySize)));
            p.Controls.Add(SubLabel(L.T("settings.overlay.duration"), Col2, gy + 70));
            var durations = new List<string>();
            for (int i = 1; i <= 20; i++)
                durations.Add(L.T("settings.overlay.seconds", (i * 0.5).ToString("0.0", CultureInfo.CurrentCulture)));
            var duration = new ModernDropDown { Location = new Point(Col2, gy + 92), Width = Col };
            duration.SetItems(durations, Settings.OverlayDuration / 500 - 1);
            p.Controls.AddRange(new Control[] { position, overlaySize, duration });
            gy += 140;
            p.Controls.Add(SubLabel(L.T("settings.overlay.details"), 16, gy));
            var details = new ToggleSwitch { Text = L.T("settings.overlay.details.text"), Checked = Settings.OverlayDetails, Location = new Point(16, gy + 26), Width = Col };
            p.Controls.Add(details);
            // rechts daneben: Farben. "Farbe der Tray-Symbole" nur, wenn die Symbole farbig sind – bei "Windows (schlicht)"
            // gilt ohnehin die Akzentfarbe, dann steht dort "Windows-Akzentfarbe" (gespeicherte Wahl bleibt, kommt mit
            // farbigem Symbolstil zurück). Liste wird beim Öffnen der Seite neu aufgebaut (Stil kann sich geändert haben).
            p.Controls.Add(SubLabel(L.T("settings.overlay.colors"), Col2, gy));
            var msgColors = new ModernDropDown { Location = new Point(Col2, gy + 22), Width = Col };
            p.Controls.Add(msgColors);
            string[] shownModes = Settings.OverlayColorModes;
            refreshMessageColors = () =>
            {
                shownModes = TrayIcons.Colored ? Settings.OverlayColorModes : Array.FindAll(Settings.OverlayColorModes, m => m != "icon");
                string cur = Settings.OverlayColors;
                if (cur == "icon" && !TrayIcons.Colored) cur = "accent";
                msgColors.SetItems(Array.ConvertAll(shownModes, k => L.T("settings.overlay.colors." + k)), Math.Max(0, Array.IndexOf(shownModes, cur)));
            };
            refreshMessageColors();
            msgColors.SelectedIndexChanged += (s, e) => { Settings.OverlayColors = shownModes[msgColors.SelectedIndex]; previewOverlay(); };
            // Farbfelder: Akzentfarbe, Farbe der Tray-Symbole, Ampel grün/rot/blau
            msgColors.Swatches = i =>
            {
                string m = shownModes[i];
                if (m == "traffic") return new[] { Color.FromArgb(46, 160, 67), Color.FromArgb(207, 34, 46), Color.FromArgb(56, 132, 255) };
                return new[] { m == "icon" && TrayIcons.Colored ? TrayIcons.IconColor : Palette.AccentBase };
            };
            gy += 76;   // (Erklärsatz zu "Ausführlich" weggelassen – die Vorschau zeigt es)

            // Aufmerksamkeits-Effekt (links) und wofür (rechts); Vorschau zeigt dafür eine Hinweis-Meldung
            p.Controls.Add(SubLabel(L.T("settings.overlay.effect"), 16, gy));
            var effect = new ModernDropDown { Location = new Point(16, gy + 22), Width = Col };
            effect.SetItems(Array.ConvertAll(Settings.OverlayEffects, k => L.T("settings.overlay.effect." + k)),
                Math.Max(0, Array.IndexOf(Settings.OverlayEffects, Settings.OverlayEffect)));
            p.Controls.Add(SubLabel(L.T("settings.overlay.effectScope"), Col2, gy));
            var effectScope = new ModernDropDown { Location = new Point(Col2, gy + 22), Width = Col };
            effectScope.SetItems(Array.ConvertAll(Settings.OverlayEffectScopes, k => L.T("settings.overlay.effectScope." + k)),
                Math.Max(0, Array.IndexOf(Settings.OverlayEffectScopes, Settings.OverlayEffectScope)));
            effectScope.Enabled = Settings.OverlayEffect != "none";
            p.Controls.AddRange(new Control[] { effect, effectScope });
            effect.SelectedIndexChanged += (s, e) =>
            {
                Settings.OverlayEffect = Settings.OverlayEffects[effect.SelectedIndex];
                effectScope.Enabled = Settings.OverlayEffect != "none";
                TrayApp.PreviewWarning = true;
                previewOverlay();
            };
            effectScope.SelectedIndexChanged += (s, e) =>
            {
                Settings.OverlayEffectScope = Settings.OverlayEffectScopes[effectScope.SelectedIndex];
                TrayApp.PreviewWarning = Settings.OverlayEffectScope == "warn";
                previewOverlay();
            };
            gy += 76;

            Separator(p, gy - 8);
            p.Controls.Add(Header(L.T("settings.messages.live"), 16, gy));
            var liveMsg = new ToggleSwitch { Text = L.T("settings.live.messages"), Checked = TrayIcons.LiveMessages, Location = new Point(16, gy + 30), Width = W - 32 };
            p.Controls.Add(liveMsg);
            liveMsg.CheckedChanged += (s, e) => TrayIcons.LiveMessages = liveMsg.Checked;
            gy += 80;

            Separator(p, gy - 10);
            p.Controls.Add(Header(L.T("settings.volumeSound"), 16, gy));
            var volumeSound = new ModernDropDown { Location = new Point(16, gy + 28), Width = Col };
            volumeSound.SetItems(new[] { L.T("settings.volumeSound.off"), L.T("settings.volumeSound.windows"), L.T("settings.volumeSound.pop") },
                Math.Max(0, Array.IndexOf(Settings.VolumeSounds, Settings.VolumeSound)));
            p.Controls.Add(volumeSound);
            volumeSound.SelectedIndexChanged += (s, e) =>
            {
                Settings.VolumeSound = Settings.VolumeSounds[volumeSound.SelectedIndex];
                VolumeFeedback.Play();   // gleich anhören
            };
            p.Height = gy + 28 + 32 + 16;

            // ---------- Schließen ----------
            // ---------- Seite "Sets" (so hoch wie die anderen Seiten) ----------
            int pagesH = Math.Max(Math.Max(pageGeneral.Height, pageIcons.Height), pageMessages.Height);
            pageSets = new SetsPage(W, bold, runProfile, pagesH) { Location = new Point(0, 64) };
            Controls.Add(pageSets);
            // ungespeicherte Befehle eines Sets: beim Schließen nachfragen (Speichern / Verwerfen)
            FormClosing += (s, e) => pageSets.ResolvePending();

            int pagesBottom = 64 + Math.Max(pagesH, pageSets.Height);
            var close = new ModernButton { Text = L.T("common.close"), Primary = true, Location = new Point(W - 16 - 98, pagesBottom + 8) };
            close.Click += (s, e) => Close();
            Controls.Add(close);
            resetButton = new ModernButton { Location = new Point(0, pagesBottom + 8) };
            int rw = 98;
            foreach (var k in ResetKeys) rw = Math.Max(rw, Dpi.Logical(TextRenderer.MeasureText(L.T(k), Font).Width) + 32);
            resetButton.Width = rw;
            resetButton.Left = close.Left - 8 - rw;
            resetButton.Click += (s, e) => { int pg = Page; BeginInvoke((Action)(() => resetPage(pg))); };   // Fenster wird neu aufgebaut: erst nach dem Klick
            Controls.Add(resetButton);
            var aboutBtn = new ModernButton { Text = L.T("about.button"), Location = new Point(16, pagesBottom + 8) };
            aboutBtn.Width = Math.Max(98, Dpi.Logical(TextRenderer.MeasureText(aboutBtn.Text, Font).Width) + 32);
            aboutBtn.Click += (s, e) => { using (var f = new AboutForm()) f.ShowDialog(this); };
            Controls.Add(aboutBtn);
            AcceptButton = close;
            CancelButton = close;
            ClientSize = new Size(W, pagesBottom + 8 + 32 + 16);

            tabGeneral.Click += (s, e) => ShowPage(0);
            tabIcons.Click += (s, e) => ShowPage(1);
            tabMessages.Click += (s, e) => ShowPage(2);
            tabSets.Click += (s, e) => ShowPage(3);
            ShowPage(0);

            // ---------- Ereignisse ----------
            language.SelectedIndexChanged += (s, e) =>
            {
                L.Setting = languages[language.SelectedIndex].Key;
                L.Load(L.Setting);
                if (onLanguageChanged != null) BeginInvoke(onLanguageChanged);
            };
            theme.SelectedIndexChanged += (s, e) =>
            {
                Theme.Mode = themeModes[theme.SelectedIndex];
                Palette.Refresh();
                foreach (Form f in Application.OpenForms)
                {
                    var mf = f as ModernForm;
                    if (mf != null) mf.ApplyTheme();
                }
            };
            overlay.CheckedChanged += (s, e) => { Settings.ShowOverlay = overlay.Checked; if (overlay.Checked) previewOverlay(); };
            position.ValueChanged += (s, e) => { Settings.OverlayPosition = position.Value; previewOverlay(); };
            // erneuter Klick auf die schon gewählte Option zeigt die Beispielmeldung nochmal
            position.Reselected += (s, e) => previewOverlay();
            overlaySize.Reselected += (s, e) => previewOverlay();
            duration.Reselected += (s, e) => previewOverlay();
            msgColors.Reselected += (s, e) => previewOverlay();
            effect.Reselected += (s, e) => { TrayApp.PreviewWarning = true; previewOverlay(); };
            effectScope.Reselected += (s, e) => { TrayApp.PreviewWarning = Settings.OverlayEffectScope == "warn"; previewOverlay(); };
            overlaySize.SelectedIndexChanged += (s, e) => { Settings.OverlaySize = Settings.OverlaySizes[overlaySize.SelectedIndex]; previewOverlay(); };
            duration.SelectedIndexChanged += (s, e) => { Settings.OverlayDuration = (duration.SelectedIndex + 1) * 500; previewOverlay(); };
            details.CheckedChanged += (s, e) => { Settings.OverlayDetails = details.Checked; previewOverlay(); };
            bool syncing = false;
            // Solange der Admin-Start aktiv ist, startet das Programm ohnehin mit Windows: Schalter an und ausgegraut
            Action syncAuto = () =>
            {
                syncing = true;
                bool viaAdmin = adminEnabled();
                auto.Checked = viaAdmin || Autostart.Enabled;
                auto.Enabled = !viaAdmin;
                auto.Invalidate();
                syncing = false;
            };
            syncAuto();
            auto.CheckedChanged += (s, e) => { if (!syncing) Autostart.Enabled = auto.Checked; };
            // Admin-Start nur bei Kamerasteuerung sinnvoll – bleibt aber bedienbar, solange er noch eingerichtet ist
            admin.Enabled = camControl.Checked || admin.Checked;
            ApplyCameraRow(camControl.Checked);
            camControl.CheckedChanged += (s, e) =>
            {
                Settings.CameraControl = camControl.Checked;
                admin.Enabled = camControl.Checked || admin.Checked;
                ApplyCameraRow(camControl.Checked);
                if (onIconsChanged != null) onIconsChanged();
            };
            admin.CheckedChanged += (s, e) =>
            {
                if (syncing) return;
                toggleAdmin();
                syncing = true;
                admin.Checked = adminEnabled();   // falls abgelehnt: Schalter zurücksetzen
                admin.Enabled = camControl.Checked || admin.Checked;
                syncing = false;
                syncAuto();
            };
        }

        void ApplyCameraRow(bool on)
        {
            foreach (var c in camRow) { c.Enabled = on; c.Invalidate(); }
            for (int i = 0; i < camLabels.Count; i++)
            {
                var l = camLabels[i];
                l.Tag = on ? (i == 0 ? null : "dim") : "disabled";   // Name normal, Belegung gedämpft
                l.ForeColor = on ? (i == 0 ? Palette.Fore : Palette.ForeDim) : Palette.Disabled;
                l.Cursor = on && i == 0 ? Cursors.Hand : Cursors.Default;
            }
        }

        static string IconName(string kind)
        {
            return L.T(kind == TrayIcons.App ? "settings.icons.app" : kind == TrayIcons.Mic ? "qp.mic" : kind == TrayIcons.Sound ? "qp.sound" : "qp.camera");
        }

        void Separator(Control parent, int y)
        {
            parent.Controls.Add(new SeparatorLine { Location = new Point(16, y), Width = W - 32 });
        }

        Label Header(string text, int x, int y)
        {
            return new Label { Text = text, Location = new Point(x, y), AutoSize = true, Font = bold };
        }

        // kleine Beschriftung über einer Auswahl
        static Label SubLabel(string text, int x, int y)
        {
            return new Label { Text = text, Location = new Point(x, y), AutoSize = true, UseMnemonic = false };
        }

        // Erklärtext in gedämpfter Farbe über die volle Breite; Rückgabe: y unter dem Text
        int AddHint(Control parent, string text, int y, int x)
        {
            int h = Dpi.Logical(TextRenderer.MeasureText(text, Font, new Size(Dpi.S(W - 16 - x), 0), TextFormatFlags.WordBreak).Height);
            parent.Controls.Add(new Label { Text = text, Tag = "dim", AutoSize = false, UseMnemonic = false, Location = new Point(x, y), Size = new Size(W - 16 - x, h + 4) });
            return y + h + 4;
        }

        int AddHint(Control parent, string text, int y)
        {
            int h = Dpi.Logical(TextRenderer.MeasureText(text, Font, new Size(Dpi.S(W - 32), 0), TextFormatFlags.WordBreak).Height);
            parent.Controls.Add(new Label { Text = text, Tag = "dim", AutoSize = false, UseMnemonic = false, Location = new Point(16, y), Size = new Size(W - 32, h + 4) });
            return y + h + 4;
        }

        public void ShowPage(int i)
        {
            // 0 Allgemein, 1 Taskleiste, 2 Meldungen, 3 Sets
            Page = i;
            resetButton.Visible = i < ResetKeys.Length;
            if (i < ResetKeys.Length) { resetButton.Text = L.T(ResetKeys[i]); resetButton.Invalidate(); }   // ModernButton zeichnet Textwechsel nicht von selbst neu
            pageGeneral.Visible = i == 0;
            pageIcons.Visible = i == 1;
            pageMessages.Visible = i == 2;
            if (i == 2 && refreshMessageColors != null) refreshMessageColors();
            pageSets.Visible = i == 3;
            tabGeneral.Primary = i == 0;
            tabIcons.Primary = i == 1;
            tabMessages.Primary = i == 2;
            tabSets.Primary = i == 3;
            tabGeneral.Invalidate();
            tabIcons.Invalidate();
            tabMessages.Invalidate();
            tabSets.Invalidate();
        }

        // Reiter "Sets" zeigen und ein bestimmtes Set auswählen (null = zuletzt ausgeführtes)
        public void ShowSets(string select)
        {
            ShowPage(3);
            pageSets.SelectSet(select);
        }

        // Eine Zeile: Auslöser, Kurzfassung der Befehle, Button "Bearbeiten…". Rückgabe: nächste y-Position.
        int AddBindingRow(Control parent, string trigger, string title, int y)
        {
            parent.Controls.Add(new Label { Text = title, Location = new Point(16, y), AutoSize = true });
            var summary = new Label
            {
                Tag = "dim", AutoSize = false, AutoEllipsis = true, UseMnemonic = false,
                Location = new Point(16, y + 22), Size = new Size(W - 32 - 140 - 12, 20),
                Text = Summary(Bindings.Get(trigger))
            };
            parent.Controls.Add(summary);
            // Button-Text auf der Grundlinie der Befehls-Zusammenfassung (gemessen: lag 8 px höher)
            var edit = new ModernButton { Text = L.T("settings.edit"), Location = new Point(W - 16 - 140, y + 14), Width = 140 };
            edit.Click += (s, e) =>
            {
                var result = CommandListDialog.Edit(this, title, Bindings.Get(trigger));
                if (result == null) return;
                Bindings.Set(trigger, result);
                summary.Text = Summary(result);
            };
            parent.Controls.Add(edit);
            return y + 58;
        }

        static string Summary(List<Command> cmds)
        {
            if (cmds.Count == 0) return L.T("settings.notAssigned");
            if (cmds.Count == 1) return cmds[0].Label;
            var labels = cmds.ConvertAll(c => c.Label);
            return L.T("settings.commandsCount", cmds.Count) + ": " + string.Join(" · ", labels.ToArray());
        }
    }

    // ======================= Sets (Reiter in den Einstellungen) =======================

    // Liste der Sets: eine Zeile je Set mit Griff-Punkten; Klick wählt, Ziehen ändert die Reihenfolge,
    // Alt+↑/↓ verschiebt per Tastatur
    class SetList : ModernControl
    {
        List<string> items = new List<string>();
        int selected = -1, hot = -1, offset;
        int pressIndex = -1, dropSlot = -1, pressY, dragY;
        bool dragging;
        public event EventHandler SelectedIndexChanged;
        public event Action<List<string>> OrderChanged;
        public string EmptyText = "";

        static int RowH { get { return Dpi.S(32); } }
        int VisibleRows { get { return Math.Max(1, (Height - 2) / RowH); } }

        public int SelectedIndex { get { return selected; } }

        public void SetItems(List<string> list, int sel)
        {
            items = new List<string>(list);
            selected = sel >= 0 && sel < items.Count ? sel : (items.Count > 0 ? 0 : -1);
            ScrollIntoView();
            Invalidate();
        }

        void ScrollIntoView()
        {
            offset = Math.Max(0, Math.Min(offset, items.Count - VisibleRows));
            if (selected >= 0 && selected < offset) offset = selected;
            if (selected >= offset + VisibleRows) offset = selected - VisibleRows + 1;
        }

        int IndexAt(int y) { int i = (y - 1) / RowH + offset; return y >= 1 && i >= 0 && i < items.Count ? i : -1; }

        void Select(int i)
        {
            if (i < 0 || i >= items.Count || i == selected) return;
            selected = i;
            ScrollIntoView();
            Invalidate();
            if (SelectedIndexChanged != null) SelectedIndexChanged(this, EventArgs.Empty);
        }

        void MoveSelected(int delta)
        {
            int j = selected + delta;
            if (selected < 0 || j < 0 || j >= items.Count) return;
            var name = items[selected];
            items[selected] = items[j];
            items[j] = name;
            selected = j;
            ScrollIntoView();
            Invalidate();
            if (OrderChanged != null) OrderChanged(new List<string>(items));
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus();
            int i = IndexAt(e.Y);
            if (e.Button == MouseButtons.Left && i >= 0) { Select(i); pressIndex = i; pressY = e.Y; }
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (pressIndex >= 0 && e.Button == MouseButtons.Left && items.Count > 1)
            {
                if (!dragging && Math.Abs(e.Y - pressY) > SystemInformation.DragSize.Height) { dragging = true; Capture = true; Cursor = Cursors.SizeNS; }
                if (dragging)
                {
                    dragY = Math.Max(0, Math.Min(Height, e.Y));
                    dropSlot = Math.Max(0, Math.Min(items.Count, (int)Math.Floor((dragY - 1) / (float)RowH + 0.5f) + offset));
                    Invalidate();
                    base.OnMouseMove(e);
                    return;
                }
            }
            int h = IndexAt(e.Y);
            if (h != hot) { hot = h; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (dragging)
            {
                int from = pressIndex, to = dropSlot;
                EndDrag();
                if (to > from) to--;
                if (from >= 0 && to >= 0 && to != from)
                {
                    var name = items[from];
                    items.RemoveAt(from);
                    items.Insert(to, name);
                    selected = to;
                    ScrollIntoView();
                    Invalidate();
                    if (OrderChanged != null) OrderChanged(new List<string>(items));
                }
            }
            pressIndex = -1;
            base.OnMouseUp(e);
        }

        protected override void OnMouseCaptureChanged(EventArgs e) { if (dragging && !Capture) EndDrag(); base.OnMouseCaptureChanged(e); }

        void EndDrag() { dragging = false; dropSlot = -1; if (Capture) Capture = false; Cursor = Cursors.Default; Invalidate(); }

        protected override void OnMouseLeave(EventArgs e) { hot = -1; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            offset = Math.Max(0, Math.Min(items.Count - VisibleRows, offset - Math.Sign(e.Delta)));
            Invalidate();
            base.OnMouseWheel(e);
        }

        protected override bool IsInputKey(Keys k) { return (k & Keys.KeyCode) == Keys.Up || (k & Keys.KeyCode) == Keys.Down || base.IsInputKey(k); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            int d = e.KeyCode == Keys.Up ? -1 : e.KeyCode == Keys.Down ? 1 : 0;
            if (d != 0) { if (e.Alt) MoveSelected(d); else Select(selected + d); e.Handled = true; }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Palette.PrepareBackground(this, g);
            float u = Dpi.F;
            var frame = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
            using (var p = Palette.Round(frame, 6 * u))
            {
                using (var b = new SolidBrush(Palette.Surface)) g.FillPath(b, p);
                using (var pen = new Pen(Focused ? Palette.Accent : Palette.Border)) g.DrawPath(pen, p);
            }
            if (items.Count == 0)
            {
                TextRenderer.DrawText(g, EmptyText, Font, ClientRectangle, Palette.ForeDim,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                return;
            }
            int rh = RowH;
            var clip = g.Clip;
            g.SetClip(new Rectangle(1, 1, Width - 2, Height - 2));
            for (int v = 0; v <= VisibleRows; v++)
            {
                int i = v + offset;
                if (i >= items.Count) break;
                var r = new Rectangle(1, 1 + v * rh, Width - 2, rh);
                bool lifted = dragging && i == pressIndex;
                if (i == selected || (i == hot && !dragging))
                    using (var p = Palette.Round(new RectangleF(r.X + 3 * u, r.Y + 2 * u, r.Width - 6 * u, r.Height - 4 * u), 4 * u))
                    using (var b = new SolidBrush(Palette.SurfaceHover)) g.FillPath(b, p);
                if (i == selected)
                {
                    float h = 14 * u;
                    using (var p = Palette.Round(new RectangleF(r.X + 8 * u, r.Y + (r.Height - h) / 2, 3 * u, h), 1.5f * u))
                    using (var b = new SolidBrush(Palette.Accent)) g.FillPath(b, p);
                }
                DrawGrip(g, r, lifted ? Palette.Disabled : Palette.ForeDim);
                TextRenderer.DrawText(g, items[i], Font, new Rectangle(r.X + Dpi.S(34), r.Y, r.Width - Dpi.S(42), r.Height),
                    lifted ? Palette.Disabled : Palette.Fore,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            }
            if (dragging && pressIndex >= 0)
            {
                // Einfügestelle als waagerechter Akzentstrich, gezogene Zeile folgt der Maus
                float ly = 1 + (dropSlot - offset) * rh;
                using (var p = Palette.Round(new RectangleF(4 * u, ly - 1.5f * u, Width - 8 * u, 3 * u), 1.5f * u))
                using (var b = new SolidBrush(Palette.Accent)) g.FillPath(b, p);
                var gr = new Rectangle(1, dragY - rh / 2, Width - 2, rh);
                using (var p = Palette.Round(new RectangleF(gr.X + 3 * u, gr.Y + 2 * u, gr.Width - 6 * u, gr.Height - 4 * u), 4 * u))
                {
                    using (var b = new SolidBrush(Color.FromArgb(230, Palette.SurfaceHover))) g.FillPath(b, p);
                    using (var pen = new Pen(Palette.Accent, 1.5f * u)) g.DrawPath(pen, p);
                }
                DrawGrip(g, gr, Palette.ForeDim);
                TextRenderer.DrawText(g, items[pressIndex], Font, new Rectangle(gr.X + Dpi.S(34), gr.Y, gr.Width - Dpi.S(42), gr.Height), Palette.Fore,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            }
            g.Clip = clip;
        }

        // zwei Spalten mit je drei Punkten: "hier anfassen" (auch im Befehlseditor)
        public static void DrawGrip(Graphics g, Rectangle r, Color c)
        {
            float u = Dpi.F, d = 2.2f * u, x0 = r.X + 17 * u, cy = r.Y + r.Height / 2f;
            using (var b = new SolidBrush(c))
                for (int col = 0; col < 2; col++)
                    for (int row = -1; row <= 1; row++)
                        g.FillEllipse(b, x0 + col * 4.5f * u - d / 2, cy + row * 4.5f * u - d / 2, d, d);
        }
    }

    // Inhalt des Reiters "Sets": Liste oben, Befehle des gewählten Sets darunter, Speichern/Verwerfen
    class SetsPage : Panel
    {
        readonly SetList list;
        readonly Label lblCommands;
        readonly CommandListEditor editor;
        readonly ModernButton btnNew, btnRename, btnDelete, btnCurrent, btnRun, btnSave, btnDiscard;
        readonly Action<Profile> runProfile;
        List<Profile> sets = new List<Profile>();
        int loadedIndex = -1;   // Set, dessen Befehle gerade im Editor stehen
        bool dirty;             // ungespeicherte Änderungen

        public bool Dirty { get { return dirty; } }

        // runProfile: führt ein Set aus (auch mit noch nicht gespeicherten Befehlen – zum Testen)
        // pageHeight: so hoch wie die anderen Reiter – der Befehlskasten nutzt den Platz
        public SetsPage(int W, Font bold, Action<Profile> runProfile, int pageHeight)
        {
            this.runProfile = runProfile;
            Width = W;
            Controls.Add(new Label { Text = L.T("settings.tab.sets"), Location = new Point(16, 8), AutoSize = true, Font = bold });
            int bw = CommandListEditor.ButtonWidth, bx = W - 16 - bw, lw = bx - 8 - 16;   // gleiche Spalten wie der Befehlseditor
            list = new SetList { Location = new Point(16, 36), Size = new Size(lw, 5 * 32 + 2), EmptyText = L.T("sets.none") };
            Controls.Add(list);
            btnNew = new ModernButton { Text = L.T("sets.new"), Location = new Point(bx, 36), Width = bw };
            btnRename = new ModernButton { Text = L.T("sets.rename"), Location = new Point(bx, 76), Width = bw };
            btnDelete = new ModernButton { Text = L.T("sets.delete"), Location = new Point(bx, 116), Width = bw };
            Controls.AddRange(new Control[] { btnNew, btnRename, btnDelete });

            lblCommands = new Label { Location = new Point(16, 212), AutoSize = false, AutoEllipsis = true, UseMnemonic = false, Size = new Size(W - 32, 20) };
            Controls.Add(lblCommands);
            int editorH = Math.Max(240, pageHeight - 236 - 8);
            editor = new CommandListEditor(W - 32, editorH) { Location = new Point(16, 236), AllowSetNext = false };
            Controls.Add(editor);
            // "Zustand übernehmen" und "Testen" rechts in der Button-Spalte des Editors
            btnCurrent = new ModernButton { Text = L.T("sets.addCurrent") };
            btnRun = new ModernButton { Text = L.T("sets.test") };
            editor.AddSideButton(btnCurrent);
            editor.AddSideButton(btnRun);
            var tips = new ToolTip();
            tips.SetToolTip(btnCurrent, L.T("sets.addCurrent.tip"));
            Disposed += (s, e) => tips.Dispose();
            // Verwerfen/Speichern abgesetzt unten in derselben Spalte
            btnDiscard = new ModernButton { Text = L.T("common.discard") };
            btnSave = new ModernButton { Text = L.T("common.save"), Primary = true };
            editor.AddSideButtonAtBottom(btnSave, 0);
            editor.AddSideButtonAtBottom(btnDiscard, 1);
            Height = 236 + editor.Height + 8;

            list.SelectedIndexChanged += (s, e) =>
            {
                if (list.SelectedIndex == loadedIndex) return;
                int target = list.SelectedIndex;
                ResolvePending();
                LoadEditor(target);
            };
            list.OrderChanged += names =>
            {
                // nur die Reihenfolge – ungespeicherte Befehle im Editor bleiben, wo sie sind
                var current = Current;
                Profiles.SetOrder(names);
                sets = Profiles.Load();
                loadedIndex = current != null ? sets.FindIndex(x => x.Name == current.Name) : -1;
                if (current != null && loadedIndex >= 0) sets[loadedIndex] = current;
                UpdateButtons();
            };
            editor.Changed += (s, e) => { dirty = true; UpdateButtons(); };
            btnNew.Click += (s, e) => NewSet();
            btnRename.Click += (s, e) => RenameSet();
            btnDelete.Click += (s, e) => DeleteSet();
            btnCurrent.Click += (s, e) => AddCurrentState();
            btnRun.Click += (s, e) =>
            {
                var p = Current;
                if (p != null) runProfile(new Profile { Name = p.Name, Commands = editor.Commands });
            };
            btnSave.Click += (s, e) => SaveCurrent();
            btnDiscard.Click += (s, e) => LoadEditor(loadedIndex);   // gespeicherten Stand wiederherstellen

            ReloadSets(null);
        }

        Profile Current { get { return loadedIndex >= 0 && loadedIndex < sets.Count ? sets[loadedIndex] : null; } }

        void UpdateButtons()
        {
            bool any = Current != null;
            btnRename.Enabled = btnDelete.Enabled = btnCurrent.Enabled = btnRun.Enabled = any;
            btnSave.Enabled = btnDiscard.Enabled = dirty;
            lblCommands.Text = any ? L.T("sets.commandsOf", Current.Name) : "";
            foreach (Control c in Controls) c.Invalidate();
        }

        public void SelectSet(string name)
        {
            ResolvePending();
            ReloadSets(name);
        }

        void ReloadSets(string select)
        {
            sets = Profiles.Load();
            int idx = select != null ? sets.FindIndex(p => p.Name == select) : sets.FindIndex(p => p.Name == Profiles.LastApplied);
            if (idx < 0) idx = sets.Count > 0 ? 0 : -1;
            list.SetItems(sets.ConvertAll(p => p.Name), idx);
            LoadEditor(idx);
        }

        void LoadEditor(int index)
        {
            if (index >= 0 && index < sets.Count) sets[index] = Profiles.Find(sets[index].Name) ?? sets[index];   // gespeicherter Stand
            loadedIndex = index >= 0 && index < sets.Count ? index : -1;
            var p = Current;
            editor.ExcludeSet = p != null ? p.Name : null;
            editor.Commands = p != null ? p.Commands : new List<Command>();
            editor.Enabled = p != null;
            dirty = false;
            UpdateButtons();
        }

        void SaveCurrent()
        {
            var p = Current;
            if (p == null || !dirty) return;
            p.Commands = editor.Commands;
            Profiles.Save(p);
            dirty = false;
            UpdateButtons();
        }

        // Ungespeicherte Änderungen: speichern oder verwerfen (beim Wechsel des Sets und beim Schließen)
        public void ResolvePending()
        {
            if (!dirty || Current == null) return;
            if (Dialogs.Ask(FindForm(), L.T("settings.tab.sets"), L.T("sets.unsaved", Current.Name), L.T("common.save"), L.T("common.discard")))
                SaveCurrent();
            else
                dirty = false;
        }

        void NewSet()
        {
            ResolvePending();
            string name = Dialogs.Prompt(FindForm(), L.T("sets.new.title"), L.T("sets.new.prompt"), "");
            if (name == null) return;
            if (Profiles.Exists(name)) { Dialogs.Info(FindForm(), L.T("sets.new.title"), L.T("sets.exists", name)); return; }
            Profiles.Save(new Profile { Name = name });
            ReloadSets(name);
        }

        void RenameSet()
        {
            var p = Current;
            if (p == null) return;
            ResolvePending();
            string name = Dialogs.Prompt(FindForm(), L.T("sets.rename.title"), L.T("sets.rename.prompt"), p.Name);
            if (name == null || name == p.Name) return;
            if (Profiles.Exists(name) && !string.Equals(name, p.Name, StringComparison.CurrentCultureIgnoreCase))
            {
                Dialogs.Info(FindForm(), L.T("sets.rename.title"), L.T("sets.exists", name));
                return;
            }
            Profiles.Rename(p.Name, name);
            ReloadSets(name);
        }

        void DeleteSet()
        {
            var p = Current;
            if (p == null) return;
            if (!Dialogs.Ask(FindForm(), L.T("sets.delete.title"), L.T("sets.delete.prompt", p.Name), L.T("sets.delete"), L.T("common.cancel"))) return;
            dirty = false;
            Profiles.Delete(p.Name);
            ReloadSets(null);
        }

        // Übernimmt den aktuellen Zustand als Befehle (ersetzt die bisherigen): Geräte, Lautstärken, stumm/an, Kameras
        void AddCurrentState()
        {
            var add = new List<Command>();
            int total, muted;

            var r = Audio.List(EDataFlow.eRender).Find(d => d.IsDefault);
            if (r != null) add.Add(new Command(Commands.PlaybackUse, r.Id, r.Name));
            var m = Audio.List(EDataFlow.eCapture).Find(d => d.IsDefault);
            if (m != null) add.Add(new Command(Commands.MicUse, m.Id, m.Name));
            // Kamera nur, wenn es mehrere gibt und genau eine aktiv ist (sonst würde das Set andere Kameras abschalten)
            var cams = Cameras.List();
            var c = Cameras.ActiveSingle(cams);
            if (cams.Count > 1 && c != null) add.Add(new Command(Commands.CamUse, c.Id, c.Name));

            if (r != null) add.Add(new Command(Commands.PlaybackVolume, Audio.GetVolumePercent(r.Id).ToString(), ""));
            if (m != null) add.Add(new Command(Commands.MicVolume, Audio.GetVolumePercent(m.Id).ToString(), ""));

            Audio.GetMicMuteState(out total, out muted);
            if (total > 0) add.Add(new Command(muted == total ? Commands.MicMute : Commands.MicUnmute));
            Audio.GetMuteState(EDataFlow.eRender, out total, out muted);
            if (total > 0) add.Add(new Command(muted == total ? Commands.SoundMute : Commands.SoundUnmute));
            if (cams.Count > 0) add.Add(new Command(Camera.IsOn ? Commands.CamOn : Commands.CamOff));

            // ersetzt die bisherigen Befehle (vorher wurde angehängt); rückgängig mit "Verwerfen"
            if (add.Count > 0) editor.ReplaceAll(add);
        }
    }

    // ======================= Admin-Rechte =======================

    static class Elevation
    {
        [DllImport("advapi32.dll", SetLastError = true)]
        static extern bool GetTokenInformation(IntPtr token, int infoClass, out int info, int length, out int returned);

        // Kann der Benutzer Admin-Rechte bekommen? Läuft schon mit Admin-Rechten, oder Administrator mit
        // eingeschränktem UAC-Token (TokenElevationTypeLimited = 3). Normale Benutzer: false.
        public static bool CanElevate
        {
            get
            {
                if (IsElevated) return true;
                try
                {
                    using (var id = WindowsIdentity.GetCurrent())
                    {
                        int type, len;
                        if (GetTokenInformation(id.Token, 18 /* TokenElevationType */, out type, 4, out len)) return type == 3;
                    }
                }
                catch (Exception) { }
                return false;
            }
        }

        public static bool IsElevated
        {
            get
            {
                try
                {
                    using (var id = WindowsIdentity.GetCurrent())
                        return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
                }
                catch (Exception) { return false; }
            }
        }

        // Führt Befehle mit Admin-Rechten aus. Läuft das Programm schon mit Admin-Rechten,
        // ohne Rückfrage, sonst mit einer UAC-Abfrage. false = abgelehnt oder fehlgeschlagen.
        public static bool Run(List<string> cmds)
        {
            if (cmds.Count == 0) return true;
            string args = "/c " + string.Join(" & ", cmds.ToArray());
            var psi = IsElevated
                ? new ProcessStartInfo("cmd.exe", args) { UseShellExecute = false, CreateNoWindow = true }
                : new ProcessStartInfo("cmd.exe", args) { Verb = "runas", UseShellExecute = true, WindowStyle = ProcessWindowStyle.Hidden };
            psi.WorkingDirectory = Environment.SystemDirectory;   // Netzlaufwerke sind mit Admin-Rechten nicht sichtbar
            try
            {
                using (var p = Process.Start(psi))
                {
                    p.WaitForExit(30000);
                    return true;
                }
            }
            catch (System.ComponentModel.Win32Exception) { return false; }   // UAC abgelehnt
        }

        public const int Declined = -2;

        // Einen Befehl mit Admin-Rechten ausführen und seine Ausgabe mitschreiben (für verständliche Fehlermeldungen).
        // Rückgabe: Exit-Code, Declined = UAC-Abfrage abgelehnt, -1 = keine Rückmeldung
        public static int RunLogged(string cmd, out string output)
        {
            output = "";
            string log = Path.Combine(Path.GetTempPath(), "AVTrayController-admin.log");
            try { File.Delete(log); } catch (Exception) { }
            string args = "/c " + cmd + " > \"" + log + "\" 2>&1";
            var psi = IsElevated
                ? new ProcessStartInfo("cmd.exe", args) { UseShellExecute = false, CreateNoWindow = true }
                : new ProcessStartInfo("cmd.exe", args) { Verb = "runas", UseShellExecute = true, WindowStyle = ProcessWindowStyle.Hidden };
            // Arbeitsordner lokal: mit Admin-Rechten sind verbundene Netzlaufwerke (z. B. Y:) nicht sichtbar
            psi.WorkingDirectory = Environment.SystemDirectory;
            int code = -1;
            try
            {
                using (var p = Process.Start(psi))
                    if (p != null && p.WaitForExit(30000)) code = p.ExitCode;
            }
            catch (System.ComponentModel.Win32Exception) { return Declined; }
            try
            {
                // schtasks schreibt in der OEM-Codepage (Umlaute)
                var enc = Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage);
                foreach (var line in File.ReadAllLines(log, enc))
                    if (line.Trim().Length > 0) { output = line.Trim(); break; }
                File.Delete(log);
            }
            catch (Exception) { }
            if (output.Length > 140) output = output.Substring(0, 137) + "…";
            return code;
        }

        // Ohne Admin-Rechte ausführen, Exit-Code und erste Zeile der Ausgabe (Fehlermeldung) zurückgeben
        public static int RunCapture(string file, string args, out string output)
        {
            output = "";
            try
            {
                var enc = Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage);
                var psi = new ProcessStartInfo(file, args)
                {
                    UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                    StandardOutputEncoding = enc, StandardErrorEncoding = enc
                };
                using (var p = Process.Start(psi))
                {
                    string text = p.StandardError.ReadToEnd() + "\n" + p.StandardOutput.ReadToEnd();
                    p.WaitForExit(15000);
                    foreach (var line in text.Split('\n'))
                        if (line.Trim().Length > 0) { output = line.Trim(); break; }
                    return p.HasExited ? p.ExitCode : -1;
                }
            }
            catch (Exception ex) { output = ex.Message; return -1; }
        }

        // Ohne Admin-Rechte ausführen und den Exit-Code zurückgeben
        public static int RunQuiet(string file, string args)
        {
            try
            {
                var psi = new ProcessStartInfo(file, args) { UseShellExecute = false, CreateNoWindow = true };
                using (var p = Process.Start(psi))
                {
                    p.WaitForExit(15000);
                    return p.HasExited ? p.ExitCode : -1;
                }
            }
            catch (Exception) { return -1; }
        }
    }

    // Autostart mit Admin-Rechten über die Aufgabenplanung – dann laufen
    // Kamera-Befehle ohne UAC-Abfrage
    static class AdminAutostart
    {
        public const string TaskName = "AV Tray Controller";

        const string TreeKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Schedule\TaskCache\Tree\";

        // Eine mit Admin-Rechten angelegte Aufgabe ist ohne Admin-Rechte oft nicht abfragbar ("schtasks /query" schlägt fehl,
        // obwohl sie existiert). Neue Aufgaben bekommen deshalb Leserechte für den Benutzer; für ältere bzw. falls das nicht
        // greift: Aufgaben-Cache in der Registry, zuletzt der eigene Merker vom Anlegen.
        public static bool Exists()
        {
            if (Elevation.RunQuiet("schtasks.exe", "/query /tn \"" + TaskName + "\"") == 0) return true;
            try
            {
                using (var k = Registry.LocalMachine.OpenSubKey(TreeKey + TaskName)) return k != null;
            }
            catch (Exception) { }
            return Settings.Get("AdminTask", "0") == "1";
        }

        // error: null = UAC abgelehnt, sonst Fehlertext (bei Erfolg ohne Bedeutung)
        public static bool Create(out string error)
        {
            string user, sid;
            using (var id = WindowsIdentity.GetCurrent()) { user = id.Name; sid = id.User.Value; }
            // Sicherheit der Aufgabe: Admins/System voll, der Benutzer darf sie lesen (Abfragen) und starten (Neustart mit
            // Admin-Rechten) – nicht ändern, sonst könnte jedes Programm ohne Admin-Rechte den Befehl austauschen
            string sddl = "D:(A;;FA;;;BA)(A;;FA;;;SY)(A;;FRFX;;;" + sid + ")";
            string xml =
                "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n" +
                "<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\r\n" +
                "  <RegistrationInfo><SecurityDescriptor>" + sddl + "</SecurityDescriptor>" +
                "<Description>AV Tray Controller beim Anmelden mit Admin-Rechten starten</Description></RegistrationInfo>\r\n" +
                "  <Triggers><LogonTrigger><Enabled>true</Enabled><UserId>" + SecurityElement.Escape(user) + "</UserId></LogonTrigger></Triggers>\r\n" +
                "  <Principals><Principal id=\"Author\"><UserId>" + SecurityElement.Escape(user) + "</UserId>" +
                "<LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>\r\n" +
                "  <Settings><MultipleInstancesPolicy>Parallel</MultipleInstancesPolicy>" +
                "<DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>" +
                "<ExecutionTimeLimit>PT0S</ExecutionTimeLimit><Priority>7</Priority></Settings>\r\n" +
                "  <Actions Context=\"Author\"><Exec><Command>" + SecurityElement.Escape(Application.ExecutablePath) + "</Command>" +
                "<Arguments>" + Program.AutostartArg + "</Arguments></Exec></Actions>\r\n" +
                "</Task>\r\n";
            string file = Path.Combine(Path.GetTempPath(), "AVTrayController-task.xml");
            File.WriteAllText(file, xml, Encoding.Unicode);
            string output;
            int code = Elevation.RunLogged("schtasks /create /tn \"" + TaskName + "\" /xml \"" + file + "\" /f", out output);
            try { File.Delete(file); } catch (Exception) { }
            error = Describe(code, output);
            if (code == 0) { Settings.Put("AdminTask", "1"); Settings.Put("AdminTaskPath", Application.ExecutablePath); }
            return code != Elevation.Declined && Exists();
        }

        public static bool Delete(out string error)
        {
            string output;
            int code = Elevation.RunLogged("schtasks /delete /tn \"" + TaskName + "\" /f", out output);
            error = Describe(code, output);
            if (code == 0) Settings.Put("AdminTask", "0");
            return code != Elevation.Declined && !Exists();
        }

        static string Describe(int code, string output)
        {
            if (code == Elevation.Declined) return null;
            if (output.Length > 0 && code != 0) return output;
            if (code == 0) return L.T("admin.notFound");   // angelegt, aber die Abfrage findet die Aufgabe nicht
            return L.T("admin.errorCode", code);
        }

        // Von Hand gestartet (ohne Admin-Rechte), obwohl der Admin-Start eingerichtet ist: still über die Aufgabe neu
        // starten – sonst käme bei jedem Kamera-Befehl die UAC-Abfrage. Nur wenn die Aufgabe genau diese EXE startet
        // (sonst liefe z. B. eine ältere Version). true = neue Instanz gestartet, diese beendet sich.
        // Warum der Neustart nicht geklappt hat (wird in den Einstellungen angezeigt), sonst null
        public static string RelaunchProblem;

        public static bool RelaunchViaTask()
        {
            if (Elevation.IsElevated) return false;
            if (!Exists()) return false;   // kein Admin-Start eingerichtet – kein Problem
            string path = Settings.Get("AdminTaskPath", null);
            if (path == null) { RelaunchProblem = L.T("admin.relaunch.noPath"); return false; }
            if (!string.Equals(path, Application.ExecutablePath, StringComparison.OrdinalIgnoreCase))
            {
                RelaunchProblem = L.T("admin.relaunch.otherExe", path);
                return false;
            }
            string output;
            int code = Elevation.RunCapture("schtasks.exe", "/run /tn \"" + TaskName + "\"", out output);
            if (code == 0) return true;
            RelaunchProblem = L.T("admin.relaunch.failed", output.Length > 0 ? output : L.T("admin.errorCode", code));
            return false;
        }

        // Ohne Admin-Rechte neu starten (nach Entfernen des Admin-Starts): explorer.exe übergibt den Start an die
        // laufende Windows-Oberfläche, die ohne Admin-Rechte läuft. Kurz warten, bis diese Instanz beendet ist.
        public static bool RestartUnelevated()
        {
            try
            {
                Process.Start(new ProcessStartInfo("cmd.exe",
                    "/c ping -n 3 127.0.0.1 >nul & explorer.exe \"" + Application.ExecutablePath + "\"")
                { UseShellExecute = false, CreateNoWindow = true });
                return true;
            }
            catch (Exception) { return false; }
        }

        // Neue Instanz mit Admin-Rechten starten (über die Aufgabe, sonst per UAC-Abfrage); danach beendet sich der
        // Aufrufer – die neue Instanz wartet beim Start, bis die alte weg ist. false = nichts gestartet
        public static bool RestartElevated()
        {
            if (Elevation.RunQuiet("schtasks.exe", "/run /tn \"" + TaskName + "\"") == 0) return true;
            try
            {
                Process.Start(new ProcessStartInfo(Application.ExecutablePath, Program.AutostartArg) { Verb = "runas", UseShellExecute = true });
                return true;
            }
            catch (Exception) { return false; }   // UAC abgelehnt
        }
    }

    // ======================= Kameras =======================

    class CameraInfo
    {
        public string Id;
        public string Name;
        public bool Enabled;
    }

    // Kameras werden über die Geräte selbst ein-/ausgeschaltet (wirkt sofort, auch auf ein
    // laufendes Bild) und zusätzlich über den Windows-Datenschutzschalter gesperrt.
    // Das Ein-/Ausschalten der Geräte braucht Admin-Rechte.
    static class Camera
    {
        const string PrivacyKey = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\webcam";
        const string RememberValue = "CamerasBeforeOff";

        static bool IsDenied(string subKey)
        {
            using (var k = Registry.CurrentUser.OpenSubKey(subKey))
            {
                var v = k == null ? null : k.GetValue("Value") as string;
                return string.Equals(v, "Deny", StringComparison.OrdinalIgnoreCase);
            }
        }

        public static bool PrivacyAllowed
        {
            get { return !IsDenied(PrivacyKey) && !IsDenied(PrivacyKey + @"\NonPackaged"); }
        }

        public static void SetPrivacy(bool allow)
        {
            string v = allow ? "Allow" : "Deny";
            using (var k = Registry.CurrentUser.CreateSubKey(PrivacyKey)) k.SetValue("Value", v);
            using (var k = Registry.CurrentUser.CreateSubKey(PrivacyKey + @"\NonPackaged")) k.SetValue("Value", v);
        }

        // An = Datenschutz erlaubt und mindestens eine Kamera aktiviert
        public static bool IsOn
        {
            get
            {
                if (!PrivacyAllowed) return false;
                var cams = Cameras.Cached();
                return cams.Count == 0 || cams.Exists(c => c.Enabled);
            }
        }

        // Rückgabe: Hinweis, falls die Geräte nicht geschaltet werden konnten, sonst null
        // Wird die Admin-Abfrage abgelehnt, bleibt alles wie vorher – auch der Datenschutzschalter.
        // (Sonst stünde die Kamera auf "aus", obwohl die Geräte noch laufen und viele Apps den Schalter ignorieren.)
        public static string Set(bool on)
        {
            var cams = Cameras.List();
            bool privacyBefore = PrivacyAllowed;
            if (!on)
            {
                var enabled = cams.FindAll(c => c.Enabled);
                SetPrivacy(false);
                if (enabled.Count > 0 && !Cameras.SetEnabled(enabled, false))
                {
                    SetPrivacy(privacyBefore);
                    return L.T("note.camsOffFailed");
                }
                // erst nach Erfolg merken, welche Kameras vorher an waren (für "Kameras an")
                if (enabled.Count > 0) Settings.PutList(RememberValue, enabled.ConvertAll(c => c.Id));
                return null;
            }
            SetPrivacy(true);
            var remembered = Settings.GetList(RememberValue);
            var toEnable = cams.FindAll(c => !c.Enabled && (remembered.Count == 0 || remembered.Contains(c.Id)));
            if (toEnable.Count == 0 && !cams.Exists(c => c.Enabled)) toEnable = cams.FindAll(c => !c.Enabled);
            if (toEnable.Count > 0 && !Cameras.SetEnabled(toEnable, true))
            {
                SetPrivacy(privacyBefore);
                return L.T("note.camsOnFailed");
            }
            return null;
        }
    }

    // Auflisten und Umschalten der Kamera-Geräte. Windows kennt keine "Standardkamera",
    // daher wird beim Umschalten die gewählte Kamera aktiviert und die anderen deaktiviert.
    static class Cameras
    {
        static List<CameraInfo> cache;
        static DateTime cacheTime;

        // Für die sekündliche Statusanzeige: höchstens alle 5 Sekunden neu abfragen
        public static List<CameraInfo> Cached()
        {
            if (cache == null || (DateTime.Now - cacheTime).TotalSeconds > 5) List();
            return cache;
        }

        public static List<CameraInfo> List()
        {
            var list = new List<CameraInfo>();
            try
            {
                using (var searcher = new ManagementObjectSearcher(
                    "SELECT Name, PNPDeviceID, ConfigManagerErrorCode, PNPClass, Service FROM Win32_PnPEntity " +
                    "WHERE PNPClass='Camera' OR PNPClass='Image'"))
                using (var results = searcher.Get())
                {
                    foreach (ManagementObject o in results)
                    {
                        using (o)
                        {
                            string name = (o["Name"] as string) ?? "Camera";
                            string cls = (o["PNPClass"] as string) ?? "";
                            string svc = (o["Service"] as string) ?? "";
                            string id = o["PNPDeviceID"] as string;
                            if (id == null) continue;
                            // Klasse "Image" enthält auch Scanner – nur Webcams übernehmen
                            if (cls == "Image" && !svc.Equals("usbvideo", StringComparison.OrdinalIgnoreCase)
                                && name.IndexOf("cam", StringComparison.OrdinalIgnoreCase) < 0) continue;
                            // Infrarot-Kameras (Windows Hello) nicht anfassen
                            if (IsInfrared(name) || SensorCameraIds().Contains(id.ToUpperInvariant())) continue;
                            uint err = o["ConfigManagerErrorCode"] == null ? 0 : Convert.ToUInt32(o["ConfigManagerErrorCode"]);
                            list.Add(new CameraInfo { Id = id, Name = name, Enabled = err != 22 /* deaktiviert */ });
                        }
                    }
                }
            }
            catch (Exception) { /* WMI nicht verfügbar */ }
            list.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
            // Gleich benannte Kameras unterscheidbar machen: "Webcam", "Webcam (2)"
            for (int i = 1; i < list.Count; i++)
            {
                int n = 1;
                for (int j = 0; j < i; j++)
                    if (list[j].Name == list[i].Name || list[j].Name.StartsWith(list[i].Name + " (")) n++;
                if (n > 1) list[i].Name += " (" + n + ")";
            }
            cache = list;
            cacheTime = DateTime.Now;
            return list;
        }

        // Geräte, die als "Sensor-Kamera" registriert sind (z. B. IR-Kameras für Windows Hello,
        // die oft genauso heißen wie die normale Webcam). Einmal pro Programmstart ermittelt.
        static List<string> sensorIds;

        static List<string> SensorCameraIds()
        {
            if (sensorIds != null) return sensorIds;
            var ids = new List<string>();
            try
            {
                var psi = new ProcessStartInfo("pnputil.exe", "/enum-interfaces /class {24E552D7-6523-47F7-A647-D3465BF1F5CA}")
                {
                    UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true
                };
                using (var p = Process.Start(psi))
                {
                    string output = p.StandardOutput.ReadToEnd();
                    p.WaitForExit(5000);
                    // Sprachunabhängig: Zeilen, deren Wert wie eine Geräteinstanz-ID aussieht (z. B. USB\VID_...)
                    foreach (var line in output.Split('\n'))
                    {
                        int i = line.IndexOf(':');
                        if (i < 0) continue;
                        string v = line.Substring(i + 1).Trim();
                        if (v.Contains("\\") && !v.StartsWith("\\") && !v.StartsWith("{")) ids.Add(v.ToUpperInvariant());
                    }
                }
            }
            catch (Exception) { }
            sensorIds = ids;
            return ids;
        }

        static bool IsInfrared(string name)
        {
            string u = " " + name.ToUpperInvariant() + " ";
            return u.Contains(" IR ") || u.Contains("INFRARED") || u.Contains("INFRAROT") || u.Contains("HELLO");
        }

        // Auswahlliste der Kameras: bei mehreren zuerst "Alle Kameras", dann jede Kamera.
        // Markiert: "Alle Kameras", wenn alle aktiv sind, sonst die (erste) aktive Kamera; -1 = keine aktiv (Kameras aus)
        static int Offset(List<CameraInfo> cams) { return cams.Count > 1 ? 1 : 0; }

        public static List<string> ChoiceNames(List<CameraInfo> cams)
        {
            var names = DeviceNames.Short(cams.ConvertAll(c => c.Name));
            if (cams.Count > 1) names.Insert(0, L.T("menu.camerasAll"));
            return names;
        }

        public static int ChoiceIndex(List<CameraInfo> cams)
        {
            if (cams.Count > 1 && cams.TrueForAll(c => c.Enabled)) return 0;
            int i = cams.FindIndex(c => c.Enabled);
            return i < 0 ? -1 : i + Offset(cams);
        }

        // Befehl zum Eintrag i der Auswahlliste
        public static Command ChoiceCommand(List<CameraInfo> cams, int i)
        {
            if (cams.Count > 1 && i == 0) return new Command(Commands.CamEnableDevices);
            i -= Offset(cams);
            return i >= 0 && i < cams.Count ? new Command(Commands.CamUse, cams[i].Id, cams[i].Name) : null;
        }

        // Die eine Kamera, die gerade als einzige aktiv ist (sonst null)
        public static CameraInfo ActiveSingle(List<CameraInfo> cams)
        {
            var enabled = cams.FindAll(c => c.Enabled);
            return enabled.Count == 1 ? enabled[0] : null;
        }

        static string Cmd(CameraInfo c, bool enable)
        {
            return "pnputil /" + (enable ? "enable" : "disable") + "-device \"" + c.Id + "\"";
        }

        public static bool SetEnabled(List<CameraInfo> cams, bool enable)
        {
            if (!Elevation.Run(cams.ConvertAll(c => Cmd(c, enable)))) { List(); return false; }
            var ids = cams.ConvertAll(c => c.Id);
            return List().TrueForAll(c => !ids.Contains(c.Id) || c.Enabled == enable);
        }

        // Nur diese Kamera aktiv lassen. Rückgabe false = abgebrochen oder fehlgeschlagen.
        public static bool ActivateOnly(string keepId, List<CameraInfo> cams)
        {
            var cmds = new List<string>();
            foreach (var c in cams)
            {
                if (c.Id == keepId && !c.Enabled) cmds.Add(Cmd(c, true));
                else if (c.Id != keepId && c.Enabled) cmds.Add(Cmd(c, false));
            }
            if (!Elevation.Run(cmds)) { List(); return false; }
            return List().TrueForAll(c => (c.Id == keepId) == c.Enabled);
        }

        public static bool EnableAll(List<CameraInfo> cams)
        {
            var off = cams.FindAll(c => !c.Enabled);
            return off.Count == 0 || SetEnabled(off, true);
        }
    }

    // ======================= Symbole =======================

    // Symbole aus "Fluent UI System Icons" (Microsoft, MIT-Lizenz) – als eingebauter Auszug der Symbolschrift
    // (assets\FluentIcons.ttf, erzeugt mit tools\make_icon_font.py). Für GDI (Tray-Symbole) per AddFontMemResourceEx,
    // für GDI+ (Meldungen, Kacheln) per PrivateFontCollection. Je Symbol gibt es Varianten für mehrere Pixelgrößen.
    static class FluentIcons
    {
        [DllImport("gdi32.dll")] static extern IntPtr AddFontMemResourceEx(IntPtr font, uint length, IntPtr pdv, out uint fonts);

        public const string Face = "FluentSystemIcons-Regular";
        // Schriftmaße: Raster 500 Einheiten, Windows-Oberlänge 545 – GDI/GDI+ setzen die Grundlinie dort
        const float EmUnits = 500f, WinAscent = 545f;

        // Name:Größe=Codepunkt (aus FluentSystemIcons-Regular.json bzw. -Filled.json für "_filled")
        static readonly string[] Table = {
            "mic:16=E7F8,20=E7F9,24=E7FA,28=E7FB,32=E7FC,48=E7FD",
            "mic_off:12=F53F,16=F540,20=E7FE,24=F541,28=F542,32=E7FF,48=E800",
            "speaker_0:16=EB37,20=EB38,24=F6F9,28=EB39,32=EB3A,48=EB3B",
            "speaker_1:16=EB3C,20=EB3D,24=F6FB,28=EB3E,32=EB3F,48=EB40",
            "speaker_2:16=EB41,20=EB42,24=EB43,28=EB44,32=EB45,48=EB46",
            "speaker_mute:16=EB49,20=EB4A,24=EB4B,28=EB4C,32=F023E,48=EB4D",
            "video:16=F84B,20=F84C,24=F84D,28=F84E,32=EDF0,48=EDF4",
            "video_off:16=F0520,20=F851,24=F852,28=F853,32=EE06,48=EE07",
            "power:20=F60E,24=F60F,28=F610",
            "important:12=F49D,16=F49E,20=F49F,24=F4A0,28=F0A7D,32=F0444",
            "checkmark:12=F293,16=E305,20=F294,24=F295,28=F296,32=F8D4,48=E306",
            "square_multiple:16=EB95,20=EB96,24=F78C,28=EEB3,32=EEB4,48=EEB5",
            // aus FluentSystemIcons-Filled: Hinweis ausgefüllt (Andi, 23.12.2026)
            "important_filled:12=F4A4,16=F4A5,20=F4A6,24=F4A7,28=F0AF9,32=F0457"
        };

        static bool? loaded;
        static PrivateFontCollection pfc;
        static Dictionary<string, SortedDictionary<int, int>> map;

        public static bool Available { get { Load(); return loaded == true; } }
        public static FontFamily Family { get { Load(); return loaded == true ? pfc.Families[0] : null; } }

        static void Load()
        {
            if (loaded != null) return;
            loaded = false;
            try
            {
                map = new Dictionary<string, SortedDictionary<int, int>>();
                foreach (var row in Table)
                {
                    var parts = row.Split(':');
                    var sizes = new SortedDictionary<int, int>();
                    foreach (var e in parts[1].Split(','))
                    {
                        var kv = e.Split('=');
                        sizes[int.Parse(kv[0])] = int.Parse(kv[1], NumberStyles.HexNumber);
                    }
                    map[parts[0]] = sizes;
                }
                using (var st = Assembly.GetExecutingAssembly().GetManifestResourceStream("FluentIcons.ttf"))
                {
                    if (st == null) return;
                    var data = new byte[st.Length];
                    st.Read(data, 0, data.Length);
                    // Speicher bleibt bis Programmende reserviert (beide Schnittstellen verweisen darauf)
                    IntPtr mem = Marshal.AllocCoTaskMem(data.Length);
                    Marshal.Copy(data, 0, mem, data.Length);
                    uint count;
                    IntPtr gdi = AddFontMemResourceEx(mem, (uint)data.Length, IntPtr.Zero, out count);
                    pfc = new PrivateFontCollection();
                    pfc.AddMemoryFont(mem, data.Length);
                    loaded = gdi != IntPtr.Zero && pfc.Families.Length > 0;
                }
            }
            catch (Exception) { loaded = false; }
        }

        // Zeichen für ein Symbol in der passenden Variante: genau die Größe, sonst die größte darunter, sonst die kleinste
        public static string Char(string name, float px)
        {
            Load();
            SortedDictionary<int, int> sizes;
            if (map == null || !map.TryGetValue(name, out sizes)) return null;
            int best = -1;
            foreach (var kv in sizes) { if (kv.Key <= px + 0.5f || best < 0) best = kv.Value; }
            return char.ConvertFromUtf32(best);
        }

        // Pixelgröße der Variante, die Char() für diese Größe wählt
        static int VariantSize(string name, float px)
        {
            SortedDictionary<int, int> sizes;
            if (map == null || !map.TryGetValue(name, out sizes)) return 0;
            int best = -1;
            foreach (var kv in sizes) { if (kv.Key <= px + 0.5f || best < 0) best = kv.Key; }
            return best;
        }

        // Abstand der Schrift-Oberkante zur Oberkante des Symbolrasters (Grundlinie liegt tiefer als das Raster hoch ist)
        public static float TopOffset(float em) { return (WinAscent - EmUnits) / EmUnits * em; }

        // Symbol als gefüllte Form (GDI+, geglättet) in der Größe des Quadrats r, optisch mittig: nach seinen
        // tatsächlichen Umrissen zentriert (die Glyphen sitzen nicht alle mittig im Raster – z. B. Lautsprecher mit
        // Schallwellen; gemessen lagen Symbole in den Meldungskreisen bis 2,5 px neben der Mitte)
        public static bool Draw(Graphics g, string name, RectangleF r, Color c)
        {
            if (!Available) return false;
            string ch = Char(name, r.Width);
            if (ch == null) return false;
            // möglichst in der Originalgröße der gewählten Variante zeichnen (auf ihr Pixelraster abgestimmt = scharf),
            // nur wenn die Variante deutlich kleiner wäre, auf die gewünschte Größe skalieren
            float em = r.Width;
            int vs = VariantSize(name, r.Width);
            if (vs > 0 && vs >= 0.8f * r.Width) em = vs;
            using (var path = new GraphicsPath())
            using (var b = new SolidBrush(c))
            {
                path.AddString(ch, Family, (int)FontStyle.Regular, em, new PointF(0, 0), StringFormat.GenericTypographic);
                var bounds = path.GetBounds();
                if (bounds.Width > 0 && bounds.Height > 0)
                    using (var m = new Matrix())
                    {
                        // kleine Symbole auf ganze Pixel (sonst zusätzlich weich), größere exakt mittig – gerundet lagen sie
                        // sichtbar einen halben Pixel oben links
                        float dx = r.X + r.Width / 2f - (bounds.X + bounds.Width / 2f), dy = r.Y + r.Height / 2f - (bounds.Y + bounds.Height / 2f);
                        if (em < 20) { dx = (float)Math.Round(dx); dy = (float)Math.Round(dy); }
                        m.Translate(dx, dy);
                        path.Transform(m);
                    }
                var mode = g.SmoothingMode;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.FillPath(b, path);
                g.SmoothingMode = mode;
            }
            return true;
        }
    }

    enum Glyph { None, Mic, Speaker, Camera, Set, Power, Warning, Check }

    // Einfache, selbst gezeichnete Symbole (Entwurfsraster 20 x 20); "inaktiv" = durchgestrichen bzw. stumm
    static class Glyphs
    {
        public static void Draw(Graphics g, Glyph kind, RectangleF r, Color c, bool active)
        {
            if (kind == Glyph.None) return;
            // Fluent UI System Icons; eigene Zeichnung unten nur, falls die Schrift nicht geladen werden kann
            string fluent = kind == Glyph.Mic ? (active ? "mic" : "mic_off")
                          : kind == Glyph.Speaker ? (active ? "speaker_2" : "speaker_mute")
                          : kind == Glyph.Camera ? (active ? "video" : "video_off")
                          : kind == Glyph.Set ? "square_multiple"
                          : kind == Glyph.Power ? "power"
                          : kind == Glyph.Warning ? "important_filled"
                          : "checkmark";
            if (FluentIcons.Draw(g, fluent, r, c)) return;
            float k = r.Width / 20f, x = r.X, y = r.Y;
            Func<float, float, PointF> P = (px, py) => new PointF(x + px * k, y + py * k);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var pen = new Pen(c, 1.7f * k) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            using (var brush = new SolidBrush(c))
            {
                switch (kind)
                {
                    case Glyph.Mic:
                        using (var path = Palette.Round(new RectangleF(x + 6.5f * k, y, 7 * k, 12 * k), 3.5f * k)) g.DrawPath(pen, path);
                        g.DrawArc(pen, x + 3 * k, y + 3 * k, 14 * k, 12 * k, 0, 180);
                        g.DrawLine(pen, P(10, 15), P(10, 19));
                        if (!active) g.DrawLine(pen, P(2, 1), P(18, 19));
                        break;
                    case Glyph.Speaker:
                        g.DrawPolygon(pen, new[] { P(1, 7), P(5, 7), P(10, 2), P(10, 18), P(5, 13), P(1, 13) });
                        if (active)
                        {
                            g.DrawArc(pen, x + 8 * k, y + 6 * k, 8 * k, 8 * k, -55, 110);
                            g.DrawArc(pen, x + 8 * k, y + 2 * k, 14 * k, 16 * k, -55, 110);
                        }
                        else
                        {
                            g.DrawLine(pen, P(13.5f, 7), P(19, 13));
                            g.DrawLine(pen, P(19, 7), P(13.5f, 13));
                        }
                        break;
                    case Glyph.Camera:
                        using (var path = Palette.Round(new RectangleF(x + 1 * k, y + 4 * k, 12 * k, 12 * k), 2.5f * k)) g.DrawPath(pen, path);
                        g.DrawPolygon(pen, new[] { P(14, 8.5f), P(19, 6), P(19, 14), P(14, 11.5f) });
                        if (!active) g.DrawLine(pen, P(1, 1), P(19, 19));
                        break;
                    case Glyph.Set:
                        using (var path = Palette.Round(new RectangleF(x + 2 * k, y + 2 * k, 13 * k, 10 * k), 2 * k)) g.DrawPath(pen, path);
                        using (var path = Palette.Round(new RectangleF(x + 5 * k, y + 8 * k, 13 * k, 10 * k), 2 * k))
                        {
                            using (var bg = new SolidBrush(Color.FromArgb(0, 0, 0, 0))) g.FillPath(bg, path);
                            g.DrawPath(pen, path);
                        }
                        break;
                    case Glyph.Power:
                        g.DrawArc(pen, x + 3 * k, y + 3.5f * k, 14 * k, 14 * k, -60, 300);
                        g.DrawLine(pen, P(10, 1.5f), P(10, 9.5f));
                        break;
                    case Glyph.Warning:
                        g.DrawLine(pen, P(10, 3), P(10, 12));
                        g.FillEllipse(brush, x + 8.8f * k, y + 15 * k, 2.4f * k, 2.4f * k);
                        break;
                    case Glyph.Check:
                        g.DrawLines(pen, new[] { P(3, 10.5f), P(8, 15), P(17, 5) });
                        break;
                }
            }
        }
    }

    // ======================= Overlay-Statusmeldung =======================

    // Halbtransparente Einblendung mit weichen, abgerundeten Kanten, Rahmen und Schatten.
    // Nicht anklickbar, nimmt keinen Fokus, passt sich Hell/Dunkel an und blendet nach ~2 s aus.
    class Overlay : Form
    {
        [StructLayout(LayoutKind.Sequential)] struct NPoint { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] struct NSize { public int W, H; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] struct Blend { public byte Op, Flags, Alpha, Format; }

        [DllImport("user32.dll")]
        static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref NPoint dst, ref NSize size,
                                               IntPtr hdcSrc, ref NPoint src, int key, ref Blend blend, int flags);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hwnd, int cmd);
        [DllImport("user32.dll")]
        static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr hdc);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);

        static int ShadowSize { get { return Dpi.S(12); } }
        [DllImport("user32.dll")] static extern bool SystemParametersInfo(uint action, uint param, ref bool value, uint ini);

        // Aufmerksamkeits-Effekte (Settings.OverlayEffect): fertige Karte ohne Feld + Feld als eigene Bilder, pro Bild
        // neu zusammengesetzt (verschoben, gedreht, Feld skaliert, Leuchtring dahinter). Fenster rundum um fxExt größer.
        Bitmap cardBmp;
        Action<Graphics> fxSquare, fxGlyph;   // zeichnen Feld bzw. Symbol an ihrer Stelle in der Karte
        bool fxOn;
        string fxName;
        int fxExt;
        float fxSpread, fxRadius;
        RectangleF fxCard;
        PointF fxTileCenter, fxGlyphPivot;
        Color fxColor;
        const double FxStart = 170;   // ms ab Einblenden (nach dem 150-ms-Aufblenden)

        // Bewegungsverläufe (Zeitanteil → Wert), wie in der Vorschau-Seite abgestimmt
        static readonly double[] ShakeT = { 0, .15, .3, .45, .6, .75, 1 }, ShakeV = { 0, -7, 6, -4, 3, -1, 0 };      // px
        static readonly double[] PulseT = { 0, .3, .55, .75, 1 }, PulseV = { 1, 1.16, .96, 1.05, 1 };                 // Faktor
        static readonly double[] TwistT = { 0, .15, .35, .55, .75, 1 }, TwistV = { 0, -3, 2.5, -1.5, .8, 0 };         // Grad
        static readonly double[] WiggleT = { 0, .15, .3, .45, .6, .75, 1 }, WiggleV = { 0, -16, 13, -9, 6, -3, 0 };   // Grad (nur Symbol)

        static double Key(double p, double[] t, double[] v)
        {
            if (p <= 0) return v[0];
            if (p >= 1) return v[v.Length - 1];
            int i = 0;
            while (i < t.Length - 2 && p > t[i + 1]) i++;
            double f = (p - t[i]) / (t[i + 1] - t[i]);
            f = f * f * (3 - 2 * f);   // weich zwischen den Punkten
            return v[i] + (v[i + 1] - v[i]) * f;
        }

        static double EffectLength(string fx)
        {
            return fx == "ring" ? 800 : fx == "pulse2" ? 1110 : fx == "shakepulse" ? 520 : fx == "twist" ? 500 : fx == "wiggle" ? 650 : 0;
        }

        // Windows-Einstellung "Animationseffekte" (Barrierefreiheit): aus → keine Effekte
        static bool AnimationsEnabled()
        {
            bool on = true;
            try { SystemParametersInfo(0x1042 /* SPI_GETCLIENTAREAANIMATION */, 0, ref on, 0); } catch (Exception) { on = true; }
            return on;
        }

        // Effekt für diese Meldung oder null
        static string EffectWanted(Color accent)
        {
            string fx = Settings.OverlayEffect;
            if (fx == "none" || !AnimationsEnabled()) return null;
            bool attention = accent == TrayApp.Orange || accent == TrayApp.LiveRed;
            return Settings.OverlayEffectScope == "all" || attention ? fx : null;
        }
        readonly System.Windows.Forms.Timer anim;
        IntPtr memDc = IntPtr.Zero, hBmp = IntPtr.Zero, oldBmp = IntPtr.Zero;
        NSize size;
        NPoint pos;
        DateTime start;
        bool shown;
        float scale = 1f;      // Größe: klein 1, mittel 1,3, groß 1,6
        int duration = 3000;   // gesamte Sichtbarkeit in ms (inkl. Ein-/Ausblenden)
        const int MaxDetailLines = 12;

        static float lineHText(Graphics g, Font f) { return g.MeasureString("Ág", f).Height; }

        // logische Einheit → Bildschirm-Pixel, mit Größenfaktor
        int Z(float v) { return (int)Math.Round(v * Dpi.F * scale); }

        public Overlay()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            anim = new System.Windows.Forms.Timer { Interval = 16 };
            anim.Tick += Animate;
            CreateHandle();
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                // LAYERED | NOACTIVATE | TOOLWINDOW | TOPMOST – nicht mehr klickdurchlässig:
                // Maustaste halten = Meldung festhalten, loslassen = schließen
                cp.ExStyle |= 0x00080000 | 0x08000000 | 0x80 | 0x8;
                return cp;
            }
        }

        // Symbolfarbe auf dem farbigen Kreis: weiß, bei hellen Akzent-/Symbolfarben dunkel (wie Windows Text auf
        // hellen Akzentflächen dunkel setzt) – Ampel- und Hinweisfarben bleiben mit weißem Symbol
        static Color GlyphOn(Color c)
        {
            if (TrayApp.IsFixedColor(c)) return Color.White;
            Func<int, double> lin = v => { double x = v / 255.0; return x <= 0.04045 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); };
            double l = 0.2126 * lin(c.R) + 0.7152 * lin(c.G) + 0.0722 * lin(c.B);
            return l > 0.30 ? Color.FromArgb(20, 20, 20) : Color.White;
        }

        public void ShowMessage(string text, Color accent, Glyph glyph, bool active)
        {
            ShowMessage(text, null, null, accent, glyph, active);
        }

        // Flächige Statuskarte: farbiges Feld mit Symbol links, fetter Text rechts (optional mit gedämpfter zweiter Zeile sub),
        // optional darunter Detailzeilen; folgt Hell/Dunkel der App. Größe, Position und Dauer aus den Einstellungen.
        public void ShowMessage(string text, string sub, List<OverlayLine> details, Color accent, Glyph glyph, bool active)
        {
            string sz = Settings.OverlaySize;
            scale = sz == "l" ? 1.6f : sz == "m" ? 1.3f : sz == "xs" ? 0.8f : 1f;
            duration = Settings.OverlayDuration;
            if (details != null && details.Count == 0) details = null;
            if (details != null && details.Count > MaxDetailLines)
            {
                details = details.GetRange(0, MaxDetailLines - 1);
                details.Add(new OverlayLine { Text = "…", Dim = true });
            }
            bool dark = Theme.IsDark;
            Color bg = dark ? Color.FromArgb(38, 38, 38) : Color.FromArgb(255, 255, 255);   // deckend: nur so lässt sich die Schrift mit ClearType zeichnen
            Color border = dark ? Color.FromArgb(70, 255, 255, 255) : Color.FromArgb(30, 0, 0, 0);
            Color fore = dark ? Color.FromArgb(245, 245, 245) : Color.FromArgb(24, 24, 24);
            Color foreDim = dark ? Color.FromArgb(200, 200, 200) : Color.FromArgb(80, 80, 80);
            int shadowAlpha = dark ? 10 : 6;
            float u = Dpi.F * scale;

            using (var font = new Font("Segoe UI Semibold", 14f * scale))   // etwas größer: bei 100 % sonst fransig
            using (var detailFont = new Font("Segoe UI", 11.5f * scale))
            using (var fontRegular = new Font("Segoe UI", 14f * scale))
            {
            // ausführlich (mit Zeilen): Feld links + farbiger Balken mit der Überschrift daneben, Zeilen mittig darunter
            // (Andis Entwurf, 23.12.2026); "Set: Name" im Balken – Bezeichnung fett, Name normal
            bool barHead = details != null;
            string barLabel = null, barValue = text;
            if (barHead)
            {
                int colon = text.IndexOf(": ");
                if (colon > 0) { barLabel = text.Substring(0, colon + 1); barValue = text.Substring(colon + 2); }
            }
            float barLabelW = 0, barTextW = 0;
            SizeF ts, ss = SizeF.Empty;
            int maxTextW = Math.Min(Z(440), Screen.PrimaryScreen.WorkingArea.Width / 2);   // längere Überschriften brechen um
            float lineH = 0, textW, blockW = 0;
            using (var tmp = new Bitmap(1, 1))
            using (var g = Graphics.FromImage(tmp))
            {
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;   // am Pixelraster ausgerichtet: bei 100 % deutlich schärfer
                ts = g.MeasureString(text, font, maxTextW);   // zu lange Texte umbrechen statt quer über den Bildschirm
                textW = ts.Width;
                if (barHead)
                {
                    var typo = StringFormat.GenericTypographic;
                    // GenericTypographic schneidet Leerzeichen am Ende ab – daher mit MeasureTrailingSpaces messen,
                    // sonst klebt der Name am Doppelpunkt ("Set:Example")
                    if (barLabel != null)
                        using (var withSpace = (StringFormat)typo.Clone())
                        {
                            withSpace.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;
                            barLabelW = g.MeasureString(barLabel + " ", font, PointF.Empty, withSpace).Width;
                        }
                    barTextW = barLabelW + g.MeasureString(barValue, barLabel != null ? fontRegular : font, PointF.Empty, typo).Width;
                    ts = g.MeasureString(text, font);
                }
                if (sub != null)
                {
                    ss = g.MeasureString(sub, detailFont, maxTextW);
                    textW = Math.Max(textW, ss.Width);
                }
                if (details != null)
                {
                    lineH = Math.Max(g.MeasureString("Ág", detailFont).Height, Z(27)) + Z(8);   // 8 px Luft zwischen den Zeilen   // Platz fürs Symbol + Luft
                    foreach (var d in details)
                        blockW = Math.Max(blockW, d.Indent * Z(18) + Z(36) + g.MeasureString(d.Text, detailFont).Width);
                }
            }
            int radius = Z(14);
            // Feld ringsum mit gleichem Abstand zum Kartenrand (links = oben = unten, nach Andis Entwurf ~15 px)
            int circle = Z(44), inset = barHead ? Z(10) : Z(15);   // mit Balken enger (Andis Entwurf)
            int barGap = Z(8), barPad = Z(14);
            // Überschrift + ggf. zweite Zeile als Block, senkrecht mittig neben dem Feld
            // zweite Zeile etwas näher an die Überschrift (MeasureString rechnet oben/unten Luft mit ein – Andi: zu weit auseinander)
            float subGap = -Z(4);
            float textBlockH = ts.Height + (sub != null ? subGap + ss.Height : 0);
            // Kopf (Feld + Text) immer wie bei der kurzen Meldung: gleiche Höhe, beides senkrecht mittig –
            // bei der ausführlichen hängen die Zeilen nur darunter (vorher rutschte die Überschrift nach oben)
            int headH = barHead ? circle + 2 * inset : Math.Max(circle + 2 * inset, (int)Math.Ceiling(textBlockH) + 2 * Z(14));
            // Zeilen: erstes Symbol 18 px unter dem Kopf, unten 18 px Rand (8 px Zeilenluft stecken in lineH)
            int cardH = details == null ? headH : headH + Z(8) + (int)Math.Ceiling(details.Count * lineH) + Z(10);
            // rechts etwa so viel Rand wie links ums Feld (MeasureString rechnet hinten noch ein paar Pixel Luft mit ein)
            int cardW = barHead ? inset + circle + barGap + barPad + (int)Math.Ceiling(barTextW) + barPad + inset
                                : inset + circle + Z(14) + (int)Math.Ceiling(textW) + Z(13);
            // Detailzeilen als Block mittig unter dem Kopf (Zeilen untereinander linksbündig); seitlich mindestens so viel
            // Rand, dass der Block unter dem Balken beginnt
            if (details != null) cardW = Math.Max(cardW, (int)Math.Ceiling(blockW) + 2 * (inset + circle + barGap));
            float blockX = ShadowSize + (float)Math.Round((cardW - blockW) / 2f);
            int w = cardW + ShadowSize * 2, h = cardH + ShadowSize * 2;

            FreeBitmap();
            using (var bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;   // am Pixelraster ausgerichtet: bei 100 % deutlich schärfer
                g.Clear(Color.Transparent);

                // dezenter, weicher Schatten
                using (var sb = new SolidBrush(Color.FromArgb(shadowAlpha, 0, 0, 0)))
                    for (int i = ShadowSize; i > 0; i -= 2)
                        using (var p = RoundRect(new RectangleF(ShadowSize - i, ShadowSize - i + 2 * Dpi.F, cardW + i * 2, cardH + i * 2), radius + i))
                            g.FillPath(sb, p);

                var card = new RectangleF(ShadowSize + 0.5f, ShadowSize + 0.5f, cardW - 1, cardH - 1);
                using (var p = RoundRect(card, radius))
                {
                    using (var b = new SolidBrush(bg)) g.FillPath(b, p);
                    using (var pen = new Pen(border, 1f)) g.DrawPath(pen, p);
                }

                // farbiges Feld mit weißem Symbol (bei Detailzeilen oben auf Höhe der Überschrift)
                float textTop = ShadowSize + (headH - textBlockH) / 2f;
                float circY = ShadowSize + (headH - circle) / 2f;
                var circ = new RectangleF(ShadowSize + inset, circY, circle, circle);
                // abgerundetes Quadrat wie überall in der App (Kacheln, Farbfelder) statt Kreis; wird zuletzt gezeichnet –
                // bei Effekten mit pulsierendem Feld in ein eigenes Bild
                Action<Graphics> drawSquare = tg =>
                {
                    using (var tb = new SolidBrush(accent))
                    using (var tp = RoundRect(circ, Z(8)))
                        tg.FillPath(tb, tp);
                };
                // Symbolgrößen so, dass Fluent-Varianten unskaliert passen (28 im großen, 20 im kleinen Feld) – bei 100 %
                // waren die auf 22 bzw. 11 px skalierten Symbole unscharf
                Action<Graphics> drawGlyph = tg =>
                {
                    float tgs = 28 * u;
                    Glyphs.Draw(tg, glyph == Glyph.None ? Glyph.Check : glyph,
                        new RectangleF(circ.X + (circle - tgs) / 2, circ.Y + (circle - tgs) / 2, tgs, tgs), GlyphOn(accent), active);
                };

                // Schrift wie im übrigen Windows mit ClearType (Kartenfläche und Balken sind deckend) und auf ganzen Pixeln –
                // grau geglättet auf halben Pixeln wirkte sie vor allem bei "Sehr klein" unscharf (Andi 27.12.2026)
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                Func<float, float> px = v => (float)Math.Round(v);
                float tx = px(circ.Right + Z(14));
                textTop = px(textTop);
                if (barHead)
                {
                    // Balken in Feldfarbe und -höhe bis kurz vor den rechten Rand, Text linksbündig, senkrecht mittig
                    var bar = new RectangleF(circ.Right + barGap, circY, ShadowSize + cardW - inset - (circ.Right + barGap), circle);
                    using (var b = new SolidBrush(accent))
                    using (var p = RoundRect(bar, Z(8)))
                        g.FillPath(b, p);
                    var typo = StringFormat.GenericTypographic;
                    float by = px(bar.Y + (bar.Height - font.GetHeight(g)) / 2f), bx = px(bar.X + barPad);
                    using (var b = new SolidBrush(GlyphOn(accent)))
                    {
                        if (barLabel != null)
                        {
                            g.DrawString(barLabel, font, b, bx, by, typo);
                            g.DrawString(barValue, fontRegular, b, px(bx + barLabelW), by, typo);
                        }
                        else g.DrawString(text, font, b, bx, by, typo);
                    }
                }
                else
                using (var b = new SolidBrush(fore))
                    g.DrawString(text, font, b, new RectangleF(tx, textTop, (float)Math.Ceiling(ts.Width) + 1, (float)Math.Ceiling(ts.Height) + 1));
                if (sub != null)
                    using (var b = new SolidBrush(foreDim))
                        g.DrawString(sub, detailFont, b, new RectangleF(tx, px(textTop + ts.Height + subGap), (float)Math.Ceiling(ss.Width) + 1, (float)Math.Ceiling(ss.Height) + 1));
                if (details != null)
                {
                    float ly = ShadowSize + headH + Z(8);
                    float ds = Z(27), gs2 = Z(20);
                    foreach (var d in details)
                    {
                        float lx = blockX + d.Indent * Z(18);
                        float cy = ly + (lineH - Z(8)) / 2f;
                        if (d.Icon != Glyph.None)
                        {
                            // kleines farbiges Feld mit weißem Symbol – grün an, rot aus, blau Gerät/Wert, grau übersprungen
                            var dc = new RectangleF(lx, cy - ds / 2f, ds, ds);
                            using (var b = new SolidBrush(d.Dim ? Color.FromArgb(120, d.Color) : d.Color))
                            using (var p = RoundRect(dc, Z(5)))
                                g.FillPath(b, p);
                            Glyphs.Draw(g, d.Icon, new RectangleF(dc.X + (ds - gs2) / 2, dc.Y + (ds - gs2) / 2, gs2, gs2), GlyphOn(d.Color), d.Active);
                        }
                        float x0 = px(lx + Z(36));
                        float ty = px(cy - lineHText(g, detailFont) / 2f);
                        // "Bezeichnung: Wert" – Bezeichnung gedämpft, Wert hell; gedämpfte Zeilen ganz gedämpft
                        int colon = d.Text.IndexOf(": ");
                        if (d.Dim || colon < 0)
                            using (var b = new SolidBrush(d.Dim ? foreDim : fore)) g.DrawString(d.Text, detailFont, b, x0, ty);
                        else
                        {
                            string label = d.Text.Substring(0, colon + 1), value = d.Text.Substring(colon + 2);
                            using (var b = new SolidBrush(foreDim)) g.DrawString(label, detailFont, b, x0, ty);
                            float lw = g.MeasureString(label + " ", detailFont, PointF.Empty, StringFormat.GenericTypographic).Width;
                            using (var b = new SolidBrush(fore)) g.DrawString(value, detailFont, b, px(x0 + lw + Z(4)), ty);
                        }
                        ly += lineH;
                    }
                }

                fxName = EffectWanted(accent);
                if (fxName != null)
                {
                    // Karte ohne Feld als Bild; Feld und Symbol werden pro Bild als Vektor neu gezeichnet (skaliert/gedreht
                    // per Transformation) – ein hochskaliertes Bild zitterte beim Pulsieren
                    cardBmp = (Bitmap)bmp.Clone();
                    fxSquare = drawSquare;
                    fxGlyph = drawGlyph;
                    fxExt = Z(20);
                    fxSpread = Z(14);
                    fxRadius = radius;
                    fxColor = accent;
                    fxCard = new RectangleF(ShadowSize, ShadowSize, cardW, cardH);
                    fxTileCenter = new PointF(circ.X + circle / 2f, circ.Y + circle / 2f);
                    fxGlyphPivot = new PointF(circ.X + circle / 2f, circ.Y + circle * 0.2f);   // pendelt wie eine Glocke von oben
                    fxOn = true;
                    Compose(0);
                }
                else
                {
                    drawSquare(g);
                    drawGlyph(g);
                    SetFrame(bmp);
                }
            }

            var wa = Screen.FromPoint(Cursor.Position).WorkingArea;
            int ex = fxOn ? fxExt : 0;   // Platz für den Effekt (Ring, Schütteln, Drehen) – Karte bleibt an derselben Stelle
            size = new NSize { W = w + 2 * ex, H = h + 2 * ex };
            string at = Settings.OverlayPosition;
            int margin = Dpi.S(24);
            int x = at[1] == 'l' ? wa.Left + margin : at[1] == 'r' ? wa.Right - w - margin : wa.Left + (wa.Width - w) / 2;
            int y = at[0] == 't' ? wa.Top + margin : at[0] == 'm' ? wa.Top + (wa.Height - h) / 2 : wa.Bottom - h - Dpi.S(60);
            pos = new NPoint { X = x - ex, Y = y - ex };
            }

            // Meldung schon sichtbar (z. B. Sets kurz nacheinander): neuen Inhalt direkt voll zeigen und NICHT erneut
            // einblenden – sonst sprang sie erst auf voll und fiel im nächsten Schritt auf unsichtbar zurück (Flackern)
            start = shown ? DateTime.Now.AddMilliseconds(-150) : DateTime.Now;
            Apply(shown ? (byte)255 : (byte)0);
            if (!shown) { ShowWindow(Handle, 4 /* SW_SHOWNOACTIVATE */); shown = true; }
            // bei jeder Meldung ganz nach vorne – auch vor andere "immer oben"-Fenster (Panel, Teams …),
            // ohne den Fokus zu nehmen. ShowWindow allein lässt das Fenster an seiner alten Stelle der Reihenfolge.
            SetWindowPos(Handle, new IntPtr(-1) /* HWND_TOPMOST */, 0, 0, 0, 0,
                0x0001 | 0x0002 | 0x0010 /* SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE */);
            anim.Start();
        }

        void Apply(byte alpha)
        {
            if (memDc == IntPtr.Zero) return;
            IntPtr screen = GetDC(IntPtr.Zero);
            var src = new NPoint();
            var blend = new Blend { Op = 0, Flags = 0, Alpha = alpha, Format = 1 /* AC_SRC_ALPHA */ };
            UpdateLayeredWindow(Handle, screen, ref pos, ref size, memDc, ref src, 0, ref blend, 2 /* ULW_ALPHA */);
            ReleaseDC(IntPtr.Zero, screen);
        }

        bool holding;   // Maustaste auf der Meldung gedrückt: nicht ausblenden
        Point grab;     // Abstand Mauszeiger – linke obere Ecke beim Anfassen (zum Ziehen)

        [DllImport("user32.dll")] static extern IntPtr SetCapture(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool ReleaseCapture();

        // Maus direkt auf Windows-Ebene: Das Fenster wird nicht über WinForms angezeigt (für WinForms "unsichtbar"),
        // und ein Klick auf ein Fenster ohne Fokus kann sonst beim Aktivieren verschluckt werden.
        protected override void WndProc(ref Message m)
        {
            switch (m.Msg)
            {
                case 0x0021:   // WM_MOUSEACTIVATE: nicht aktivieren, Klick aber durchlassen
                    m.Result = new IntPtr(3);   // MA_NOACTIVATE
                    return;
                case 0x0084:   // WM_NCHITTEST: die ganze Karte ist klickbar
                    m.Result = new IntPtr(1);   // HTCLIENT
                    return;
                case 0x0201:   // WM_LBUTTONDOWN: festhalten
                    if (shown)
                    {
                        holding = true;
                        var c = Cursor.Position;
                        grab = new Point(c.X - pos.X, c.Y - pos.Y);
                        Apply(255);
                        SetCapture(Handle);   // Loslassen auch außerhalb der Karte mitbekommen
                    }
                    return;
                case 0x0200:   // WM_MOUSEMOVE: festgehaltene Meldung mit der Maus verschieben
                    if (holding)
                    {
                        var c = Cursor.Position;
                        pos = new NPoint { X = c.X - grab.X, Y = c.Y - grab.Y };
                        Apply(255);
                    }
                    return;
                case 0x0202:   // WM_LBUTTONUP: schließen
                    if (holding) { holding = false; ReleaseCapture(); HideNow(); }
                    return;
                case 0x0215:   // WM_CAPTURECHANGED: Festhalten endet (z. B. Fenster­wechsel)
                    if (holding) { holding = false; HideNow(); }
                    break;
            }
            base.WndProc(ref m);
        }

        void HideNow()
        {
            anim.Stop();
            ShowWindow(Handle, 0 /* SW_HIDE */);
            shown = false;
            FreeBitmap();
        }

        // neues Bild in den Fenster-Speicher (erstes Mal: Speicher anlegen)
        void SetFrame(Bitmap b)
        {
            IntPtr nb = b.GetHbitmap(Color.FromArgb(0));
            if (memDc == IntPtr.Zero)
            {
                IntPtr screen = GetDC(IntPtr.Zero);
                memDc = CreateCompatibleDC(screen);
                ReleaseDC(IntPtr.Zero, screen);
                oldBmp = SelectObject(memDc, nb);
            }
            else
            {
                SelectObject(memDc, nb);
                DeleteObject(hBmp);
            }
            hBmp = nb;
        }

        // Bild zum Zeitpunkt ms (ab Einblenden) zusammensetzen; vor bzw. nach dem Effekt = ruhende Karte (pixelgenau)
        void Compose(double ms)
        {
            if (cardBmp == null) return;
            double t = ms - FxStart;
            float dx = 0, ang = 0, sc = 1, glyphAng = 0;
            double ring = -1;
            switch (fxName)
            {
                case "ring": ring = t / 800; break;
                case "pulse2": sc = (float)(Key(t / 520, PulseT, PulseV) * Key((t - 590) / 520, PulseT, PulseV)); break;
                case "shakepulse":
                    dx = (float)(Key(t / 420, ShakeT, ShakeV) * Dpi.F * scale);
                    sc = (float)Key(t / 520, PulseT, PulseV);
                    break;
                case "twist": ang = (float)Key(t / 500, TwistT, TwistV); break;
                case "wiggle": glyphAng = (float)Key(t / 650, WiggleT, WiggleV); break;
            }
            int e = fxExt, cw = cardBmp.Width, ch = cardBmp.Height;
            using (var fb = new Bitmap(cw + 2 * e, ch + 2 * e, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            using (var g = Graphics.FromImage(fb))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.Half;   // 1:1 ohne Verschiebung um einen halben Pixel
                float cx = e + fxCard.X + fxCard.Width / 2f, cy = e + fxCard.Y + fxCard.Height / 2f;
                if (dx != 0 || ang != 0)
                {
                    g.TranslateTransform(cx + dx, cy);
                    g.RotateTransform(ang);
                    g.TranslateTransform(-cx, -cy);
                }
                if (ring > 0 && ring < 1)
                {
                    // Schein breitet sich aus und verblasst
                    double eased = 1 - Math.Pow(1 - ring, 3);
                    float spread = (float)(fxSpread * eased);
                    var r = new RectangleF(e + fxCard.X, e + fxCard.Y, fxCard.Width, fxCard.Height);
                    r.Inflate(spread, spread);
                    using (var b = new SolidBrush(Color.FromArgb((int)(150 * (1 - ring)), fxColor)))
                    using (var path = RoundRect(r, fxRadius + spread))
                        g.FillPath(b, path);
                }
                g.DrawImage(cardBmp, new Rectangle(e, e, cw, ch));
                // Feld + Symbol in Kartenkoordinaten (um e versetzt); Puls = um die Feldmitte skaliert
                g.PixelOffsetMode = PixelOffsetMode.Default;   // Vektoren wie beim normalen Zeichnen der Karte
                g.TranslateTransform(e, e);
                if (sc != 1)
                {
                    g.TranslateTransform(fxTileCenter.X, fxTileCenter.Y);
                    g.ScaleTransform(sc, sc);
                    g.TranslateTransform(-fxTileCenter.X, -fxTileCenter.Y);
                }
                fxSquare(g);
                if (glyphAng != 0)
                {
                    // nur das Symbol pendelt (um einen Punkt oben im Feld), das Feld bleibt ruhig
                    g.TranslateTransform(fxGlyphPivot.X, fxGlyphPivot.Y);
                    g.RotateTransform(glyphAng);
                    g.TranslateTransform(-fxGlyphPivot.X, -fxGlyphPivot.Y);
                }
                fxGlyph(g);
                SetFrame(fb);
            }
        }

        void Animate(object sender, EventArgs e)
        {
            double ms = (DateTime.Now - start).TotalMilliseconds;
            if (fxOn)
            {
                if (ms >= FxStart + EffectLength(fxName)) { fxOn = false; Compose(0); }   // ruhende Karte
                else if (ms > FxStart) Compose(ms);
                if (holding) Apply(255);
            }
            if (holding) return;   // festgehalten
            int fadeOut = Math.Min(300, duration / 3);
            if (ms < 150) Apply((byte)(255 * ms / 150));
            else if (ms < duration - fadeOut) Apply(255);
            else if (ms < duration) Apply((byte)(255 * (duration - ms) / fadeOut));
            else
            {
                anim.Stop();
                ShowWindow(Handle, 0 /* SW_HIDE */);
                shown = false;
                FreeBitmap();
            }
        }

        void FreeBitmap()
        {
            fxOn = false;
            if (cardBmp != null) { cardBmp.Dispose(); cardBmp = null; }
            fxSquare = fxGlyph = null;
            if (memDc == IntPtr.Zero) return;
            SelectObject(memDc, oldBmp);
            DeleteObject(hBmp);
            DeleteDC(memDc);
            memDc = hBmp = oldBmp = IntPtr.Zero;
        }

        protected override void Dispose(bool disposing)
        {
            anim.Stop();
            FreeBitmap();
            base.Dispose(disposing);
        }

        static GraphicsPath RoundRect(RectangleF r, float radius)
        {
            var path = new GraphicsPath();
            float d = radius * 2;
            path.AddArc(r.Left, r.Top, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Top, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    // ======================= Globaler Hotkey (Strg+Alt+M) =======================

    // Einstellung des globalen Tastenkürzels: an/aus und Tastenkombination (Standard Strg+Alt+M)
    static class HotkeySetting
    {
        [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint mapType);

        public const uint ModAlt = 0x1, ModCtrl = 0x2, ModShift = 0x4;
        const string Default = "3:77";   // Strg+Alt (2|1), M (0x4D)

        public static bool Enabled
        {
            get { return Settings.Get("HotkeyOn", "1") == "1"; }
            set { Settings.Put("HotkeyOn", value ? "1" : "0"); }
        }

        public static void Get(out uint mods, out uint vk)
        {
            string v = Settings.Get("HotkeyKeys", Default);
            var parts = v.Split(':');
            if (parts.Length != 2 || !uint.TryParse(parts[0], out mods) || !uint.TryParse(parts[1], out vk) || vk == 0 || (mods & (ModCtrl | ModAlt)) == 0)
            {
                mods = ModCtrl | ModAlt; vk = 0x4D;
            }
        }

        public static void Set(uint mods, uint vk) { Settings.Put("HotkeyKeys", mods + ":" + vk); }

        public static string Current { get { uint m, k; Get(out m, out k); return Text(m, k); } }

        // z. B. "Strg + Alt + M" (Tastennamen in der App-Sprache, Zeichen nach Tastaturbelegung)
        public static string Text(uint mods, uint vk)
        {
            var parts = new List<string>();
            if ((mods & ModCtrl) != 0) parts.Add(L.T("key.ctrl"));
            if ((mods & ModAlt) != 0) parts.Add(L.T("key.alt"));
            if ((mods & ModShift) != 0) parts.Add(L.T("key.shift"));
            parts.Add(KeyName(vk));
            return string.Join(" + ", parts.ToArray());
        }

        static string KeyName(uint vk)
        {
            var k = (Keys)vk;
            if (k >= Keys.F1 && k <= Keys.F24) return k.ToString();
            if (k >= Keys.NumPad0 && k <= Keys.NumPad9) return L.T("key.num", (char)('0' + (k - Keys.NumPad0)));
            if (k == Keys.Space) return L.T("key.space");
            uint c = MapVirtualKey(vk, 2 /* MAPVK_VK_TO_CHAR */) & 0x7FFF;
            if (c > 32) return char.ToUpper((char)c).ToString();
            return k.ToString();
        }
    }

    class HotkeyWindow : NativeWindow, IDisposable
    {
        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hWnd, int id, uint mods, uint vk);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        const int WM_HOTKEY = 0x0312;
        const uint MOD_ALT = 0x1, MOD_CONTROL = 0x2, MOD_NOREPEAT = 0x4000;
        readonly Action onHotkey;
        public bool Registered { get; private set; }
        // Tastenkürzel ist von einem anderen Programm belegt (für den Hinweis in den Einstellungen)
        public static bool Taken;

        public HotkeyWindow(Action onHotkey, uint mods, uint vk)
        {
            this.onHotkey = onHotkey;
            CreateHandle(new CreateParams());
            Registered = RegisterHotKey(Handle, 1, mods | MOD_NOREPEAT, vk);
            Taken = !Registered;
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_HOTKEY) onHotkey();
            base.WndProc(ref m);
        }

        public void Dispose()
        {
            if (Registered) UnregisterHotKey(Handle, 1);
            DestroyHandle();
        }
    }

    // ======================= Modernes Menü (Hell/Dunkel) =======================

    static class Theme
    {
        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        public static readonly Font MenuFont = new Font("Segoe UI", 9.75f);

        // Tray-Menüs folgen dem Windows-Modus (Taskleiste), nicht dem App-Modus
        // Darstellung: "system" (wie Windows), "light" oder "dark"
        public const string ModeSystem = "system", ModeLight = "light", ModeDark = "dark";

        public static string Mode
        {
            get { return Settings.Get("ThemeMode", ModeSystem); }
            set { Settings.Put("ThemeMode", value); }
        }

        public static bool IsDark
        {
            get
            {
                string mode = Mode;
                if (mode == ModeLight) return false;
                if (mode == ModeDark) return true;
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    object v = k == null ? null : k.GetValue("SystemUsesLightTheme");
                    return v is int && (int)v == 0;
                }
            }
        }

        public static readonly bool IsWin11 = GetBuild() >= 22000;

        static int GetBuild()
        {
            try
            {
                using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                {
                    int b;
                    return k != null && int.TryParse(k.GetValue("CurrentBuildNumber") as string, out b) ? b : 0;
                }
            }
            catch (Exception) { return 0; }
        }

        // Windows 11: echte abgerundete Ecken mit Rahmen und Schatten
        public static void RoundCorners(IntPtr hwnd)
        {
            if (!IsWin11) return;
            try
            {
                int round = 2;   // DWMWCP_ROUND
                DwmSetWindowAttribute(hwnd, 33 /* DWMWA_WINDOW_CORNER_PREFERENCE */, ref round, sizeof(int));
            }
            catch (Exception) { }
        }

        public static void StyleDropDown(ToolStripDropDown dd)
        {
            dd.Font = MenuFont;
            dd.ImageScalingSize = new Size(Dpi.S(16), Dpi.S(16));   // Häkchen-Spalte mitskalieren
            // Luft über dem ersten und unter dem letzten Eintrag (Padding des Menüs selbst wird ignoriert)
            dd.Opening += (s, e) => ApplyEdgeMargins(dd);
            dd.HandleCreated += (s, e) => RoundCorners(dd.Handle);
            dd.Opened += (s, e) => SpaceFromParent(dd);
            dd.ItemAdded += (s, e) => StyleItem(e.Item);
            foreach (ToolStripItem i in dd.Items) StyleItem(i);
        }

        // Untermenüs: kleiner Abstand zum übergeordneten Menü. WinForms setzt sie direkt an dessen Rand –
        // die beiden Rahmen und die abgerundete Ecke ergeben dann eine doppelte, unsaubere Kante.
        static void SpaceFromParent(ToolStripDropDown dd)
        {
            if (dd.OwnerItem == null || dd.OwnerItem.Owner == null) return;
            var parent = dd.OwnerItem.Owner;
            if (!(parent is ToolStripDropDown)) return;   // nur echte Untermenüs, keine Auswahllisten
            var pr = parent.RectangleToScreen(parent.ClientRectangle);
            int gap = Dpi.S(4);
            var area = Screen.FromRectangle(pr).WorkingArea;
            int x = dd.Left;
            if (dd.Left >= pr.Left + pr.Width / 2)        // rechts vom Menü geöffnet
            {
                if (pr.Right + gap + dd.Width <= area.Right) x = pr.Right + gap;
            }
            else                                           // links davon (kein Platz rechts)
            {
                if (pr.Left - gap - dd.Width >= area.Left) x = pr.Left - gap - dd.Width;
            }
            // senkrecht wie bei Windows: erster Eintrag des Untermenüs auf Höhe des öffnenden Eintrags
            // (sonst sitzt er um den oberen Innenabstand zu tief); am Bildschirmrand nach oben ausweichen
            int y = dd.Top;
            ToolStripItem first = null;
            foreach (ToolStripItem i in dd.Items) if (i.Available) { first = i; break; }
            if (first != null)
            {
                int ownerTop = parent.PointToScreen(dd.OwnerItem.Bounds.Location).Y;
                y = ownerTop - first.Bounds.Top;
                if (y + dd.Height > area.Bottom) y = area.Bottom - dd.Height;
                if (y < area.Top) y = area.Top;
            }
            if (x != dd.Left || y != dd.Top) dd.Location = new Point(x, y);
        }

        static void ApplyEdgeMargins(ToolStripDropDown dd)
        {
            ToolStripItem first = null, last = null;
            foreach (ToolStripItem i in dd.Items)
            {
                if (!i.Available) continue;
                if (first == null) first = i;
                last = i;
                if (!(i is ToolStripSeparator)) i.Margin = Padding.Empty;
            }
            if (first == null) return;
            int m = Dpi.S(6);
            first.Margin = new Padding(0, m, 0, first == last ? m : 0);
            if (last != first) last.Margin = new Padding(0, 0, 0, m);
        }

        static void StyleItem(ToolStripItem item)
        {
            if (!(item is ToolStripSeparator)) item.Padding = new Padding(0, Dpi.S(5), 0, Dpi.S(5));
        }
    }

    class ModernRenderer : ToolStripProfessionalRenderer
    {
        public static bool Dark;

        public ModernRenderer() { RoundedEdges = false; }

        static Color Back { get { return Dark ? Color.FromArgb(44, 44, 44) : Color.FromArgb(249, 249, 249); } }
        static Color Fore { get { return Dark ? Color.FromArgb(242, 242, 242) : Color.FromArgb(28, 28, 28); } }
        static Color Disabled { get { return Dark ? Color.FromArgb(125, 125, 125) : Color.FromArgb(160, 160, 160); } }
        static Color Hover { get { return Dark ? Color.FromArgb(62, 62, 62) : Color.FromArgb(232, 232, 232); } }
        static Color Line { get { return Dark ? Color.FromArgb(68, 68, 68) : Color.FromArgb(222, 222, 222); } }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            using (var b = new SolidBrush(Back)) e.Graphics.FillRectangle(b, e.AffectedBounds);
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            if (Theme.IsWin11) return;   // Windows 11 zeichnet Rahmen und Ecken selbst
            var r = new Rectangle(0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
            using (var p = new Pen(Line)) e.Graphics.DrawRectangle(p, r);
        }

        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e) { /* kein grauer Rand */ }

        // Einträge eines Auswahlfelds: gewählter Eintrag hinterlegt + Akzentstrich links (wie Windows 11)
        public const string ChoiceTag = "choice";
        // Abschnittsüberschrift im Menü (z. B. "Wiedergabegerät" über der Geräteliste)
        public const string HeaderTag = "header";
        // Überschriften-Eintrag kann einen grauen Zusatz tragen (HeaderMenuItem.Note, z. B. "nicht gefunden")

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            var mi = e.Item as ToolStripMenuItem;
            bool chosen = mi != null && ChoiceTag.Equals(mi.Tag) && mi.Checked;
            bool hot = e.Item.Selected && e.Item.Enabled;
            if (!chosen && !hot) return;
            int u4 = Dpi.S(4);
            var r = new Rectangle(u4, 1, e.Item.Width - 2 * u4, e.Item.Height - 2);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = RoundRect(r, u4))
            using (var b = new SolidBrush(Hover))
                e.Graphics.FillPath(b, path);
            if (chosen)
            {
                float u = Dpi.F, h = Math.Min(16 * u, r.Height - 8 * u);
                using (var path = Palette.Round(new RectangleF(r.X + 5 * u, r.Y + (r.Height - h) / 2, 3 * u, h), 1.5f * u))
                using (var b = new SolidBrush(Palette.Accent))
                    e.Graphics.FillPath(b, path);
            }
        }

        // Menüeinträge mit Tag "switch" zeigen rechts einen Ein/Aus-Schalter (Zustand = Checked).
        // Der Platz dafür wird über ShortcutKeyDisplayString reserviert.
        public const string SwitchTag = "switch";
        public const string SwitchSpace = "\u2003\u2003\u2003\u2003";

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            // WinForms legt das Textfeld nicht mittig in die Zeile (Text saß ~4 px zu hoch) –
            // daher selbst zeichnen, mittig zur ganzen Zeilenhöhe (dieselbe Mitte wie die Hover-Fläche)
            var full = new Rectangle(e.TextRectangle.X, 0, e.TextRectangle.Width, e.Item.Height);
            var mi = e.Item as ToolStripMenuItem;
            if (mi != null && SwitchTag.Equals(mi.Tag) && e.Text == mi.ShortcutKeyDisplayString)
            {
                rightGap = e.Item.Width - full.Right;   // für die Pfeile: bündig mit dem rechten Ende der Schalter
                DrawSwitch(e.Graphics, full, mi.Checked, mi.Selected);
                return;
            }
            var flags = (e.TextFormat & ~(TextFormatFlags.Bottom | TextFormatFlags.VerticalCenter))
                        | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine;
            if (HeaderTag.Equals(e.Item.Tag))
            {
                // fett und in voller Textfarbe, damit sich die Überschrift klar von den Geräten darunter abhebt
                var hi = e.Item as HeaderMenuItem;
                using (var f = new Font(e.TextFont, hi != null && !hi.Bold ? FontStyle.Regular : FontStyle.Bold))
                {
                    full.Offset(0, TextNudge(f));
                    // WinForms ruft das zweimal auf: für den Text und für die (leere) Tastenkürzel-Spalte rechts.
                    // Überschrift im ersten Aufruf, grauer Zusatz im zweiten – rechtsbündig wie die Schalter.
                    bool main = mi == null || e.Text == mi.Text;
                    if (main) { TextRenderer.DrawText(e.Graphics, e.Text, f, full, Fore, flags); return; }
                    if (hi == null || string.IsNullOrEmpty(hi.Note)) return;
                    // gleiche Grundlinie: Oberkante der fetten Zeile (wie GDI sie senkrecht mittig setzt) + Ascent fett − Ascent normal
                    int top = full.Y + (full.Height - FontMetrics.Height(f)) / 2 + FontMetrics.Ascent(f) - FontMetrics.Ascent(e.TextFont);
                    int right = full.Right - Dpi.S(2);   // gemessen: endete 4 px links der Schalter-Kante – jetzt 2 px
                    var r2 = new Rectangle(full.X - Dpi.S(200), top, right - (full.X - Dpi.S(200)), FontMetrics.Height(e.TextFont));
                    TextRenderer.DrawText(e.Graphics, hi.Note, e.TextFont, r2, Disabled,
                        (flags & ~(TextFormatFlags.VerticalCenter | TextFormatFlags.Left)) | TextFormatFlags.Top | TextFormatFlags.Right | TextFormatFlags.NoPadding);
                }
                return;
            }
            full.Offset(0, TextNudge(e.TextFont));
            TextRenderer.DrawText(e.Graphics, e.Text, e.TextFont, full, e.Item.Enabled ? Fore : Disabled, flags);
        }

        // Senkrechte Korrektur in Pixeln, damit die Großbuchstaben optisch mittig sitzen:
        // VerticalCenter zentriert die ganze Zeilenbox, bei Segoe UI ist die Unterlänge aber größer als der Platz über den Versalien
        static int TextNudge(Font f)
        {
            var ff = f.FontFamily;
            float em = ff.GetEmHeight(f.Style);
            float asc = ff.GetCellAscent(f.Style), desc = ff.GetCellDescent(f.Style);
            float px = f.SizeInPoints / 72f * 96f * Dpi.F;
            float capHalf = 0.35f * em;   // Versalhöhe ≈ 0,7 em (Segoe UI)
            return (int)Math.Round(((asc - desc) / 2f - capHalf) * px / em);
        }

        static void DrawSwitch(Graphics g, Rectangle area, bool on, bool hover)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float u = Dpi.F;
            var r = new RectangleF(area.Right - 38 * u, area.Top + (area.Height - 18 * u) / 2f, 36 * u, 18 * u);
            float knob = (hover ? 12 : 10) * u;
            using (var path = Palette.Round(r, 9 * u))
            {
                if (on)
                {
                    using (var b = new SolidBrush(Palette.Accent)) g.FillPath(b, path);
                    using (var b = new SolidBrush(Palette.OnAccent))
                        g.FillEllipse(b, r.Right - 4 * u - knob, r.Top + (r.Height - knob) / 2, knob, knob);
                }
                else
                {
                    using (var pen = new Pen(Palette.ForeDim, 1.2f * u)) g.DrawPath(pen, path);
                    using (var b = new SolidBrush(Palette.ForeDim))
                        g.FillEllipse(b, r.Left + 4 * u, r.Top + (r.Height - knob) / 2, knob, knob);
                }
            }
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            int y = e.Item.Height / 2;
            using (var p = new Pen(Line)) e.Graphics.DrawLine(p, Dpi.S(12), y, e.Item.Width - Dpi.S(12), y);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            if (SwitchTag.Equals(e.Item.Tag) || ChoiceTag.Equals(e.Item.Tag)) return;   // Schalter bzw. Akzentstrich statt Häkchen
            var r = e.ImageRectangle;
            float cx = r.Left + r.Width / 2f, cy = r.Top + r.Height / 2f, u = Dpi.F;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var p = new Pen(Fore, 1.7f * u))
                e.Graphics.DrawLines(p, new[]
                {
                    new PointF(cx - 4.5f * u, cy), new PointF(cx - 1.5f * u, cy + 3 * u), new PointF(cx + 4.5f * u, cy - 3.5f * u)
                });
        }

        // Untermenü-Pfeil als feiner Winkel, passend zur Skalierung
        // Abstand vom rechten Rand der Zeile bis zur Schalter-Spalte (beim Zeichnen der Schalter gemessen); -1 = unbekannt
        int rightGap = -1;

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            // Nicht e.ArrowRectangle verwenden: WinForms legt es bei hoher Skalierung direkt an den Rand.
            // Spitze bündig mit dem rechten Ende der Schalter (Schalter enden 2 px vor ihrer Spalte). Der Abstand hängt
            // von Menübreite und Skalierung ab – daher gemessen; fester Wert nur, solange noch kein Schalter gezeichnet wurde
            // (gemessen 100 %: fester Wert lag 11 px rechts der Schalter).
            float u = Dpi.F, cy = e.Item.Height / 2f;
            float cx = rightGap >= 0 ? e.Item.Width - rightGap - 2 * u - 2 * u : e.Item.Width - 20 * u;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var p = new Pen(e.Item.Enabled ? Fore : Disabled, 1.3f * u))
                e.Graphics.DrawLines(p, new[] { new PointF(cx - 2 * u, cy - 4 * u), new PointF(cx + 2 * u, cy), new PointF(cx - 2 * u, cy + 4 * u) });
        }

        static GraphicsPath RoundRect(Rectangle r, int radius)
        {
            var path = new GraphicsPath();
            int d = radius * 2;
            path.AddArc(r.Left, r.Top, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Top, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    // ======================= Schnelleinstellungen-Panel =======================

    // Kachel zum Umschalten (Mikrofone, Ton, Kameras)
    class Tile : ModernControl
    {
        public Glyph Icon;
        public string Caption = "", State = "";
        bool on;

        public bool On { get { return on; } set { if (on != value) { on = value; Invalidate(); } } }

        // Roter Punkt oben rechts: eine App benutzt das Gerät gerade
        bool live;
        public bool Live { get { return live; } set { if (live != value) { live = value; Invalidate(); } } }

        public Tile() { Cursor = Cursors.Hand; }

        protected override void OnKeyUp(KeyEventArgs e) { if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) OnClick(EventArgs.Empty); base.OnKeyUp(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Palette.PrepareBackground(this, g);
            float u = Dpi.F;
            var r = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
            Color fill = on ? (hover ? Palette.AccentHover : Palette.Accent) : (hover ? Palette.SurfaceHover : Palette.Surface);
            Color fore = on ? Palette.OnAccent : Palette.Fore;
            using (var p = Palette.Round(r, 6 * u))
            {
                using (var b = new SolidBrush(fill)) g.FillPath(b, p);
                if (!on) using (var pen = new Pen(Palette.Border)) g.DrawPath(pen, p);
            }
            if (Focused && ShowFocusCues)
                using (var p = Palette.Round(new RectangleF(3 * u, 3 * u, Width - 6 * u, Height - 6 * u), 4 * u))
                using (var pen = new Pen(Color.FromArgb(160, fore))) g.DrawPath(pen, p);

            Glyphs.Draw(g, Icon, new RectangleF(12 * u, 11 * u, 20 * u, 20 * u), fore, on);
            if (live)
            {
                float d = 9 * u, ring = 2 * u;
                var dot = new RectangleF(Width - 12 * u - d, 12 * u, d, d);
                using (var b = new SolidBrush(fill)) g.FillEllipse(b, dot.X - ring, dot.Y - ring, d + 2 * ring, d + 2 * ring);
                using (var b = new SolidBrush(Color.FromArgb(232, 17, 35))) g.FillEllipse(b, dot);
            }
            using (var bold = new Font(Font, FontStyle.Bold))
                TextRenderer.DrawText(g, Caption, bold, new Rectangle(Dpi.S(12), Height - Dpi.S(42), Width - Dpi.S(16), Dpi.S(20)), fore,
                    TextFormatFlags.Left | TextFormatFlags.Bottom | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            Color dim = on ? Color.FromArgb(200, fore) : Palette.ForeDim;
            TextRenderer.DrawText(g, State, Font, new Rectangle(Dpi.S(12), Height - Dpi.S(23), Width - Dpi.S(16), Dpi.S(18)), dim,
                TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    // Set-Auswahl als "Chips" mit Zeilenumbruch; letzter Chip öffnet die Bearbeitung
    class ChipBar : ModernControl
    {
        List<string> items = new List<string>();
        string active, editText = "";
        readonly List<Rectangle> rects = new List<Rectangle>();
        int hot = -1;
        public event Action<string> ChipClicked;
        public event Action EditClicked;
        // neue Reihenfolge nach Drag & Drop (Namen in neuer Folge)
        public event Action<List<string>> OrderChanged;

        // Drag & Drop: Chip gedrückt halten und ziehen; ein normaler Klick führt das Set weiter aus
        int pressIndex = -1, dropSlot = -1;
        Point pressPoint, dragPos;
        bool dragging, suppressClick;

        public void SetItems(List<string> list, string activeName, string edit)
        {
            items = new List<string>(list);
            active = activeName;
            editText = edit;
            Relayout();
        }

        // Chips anordnen und die nötige Höhe setzen (alles in Bildschirm-Pixeln)
        public void Relayout()
        {
            rects.Clear();
            int x = 0, y = 0, h = Dpi.S(28), gap = Dpi.S(6);
            for (int i = 0; i <= items.Count; i++)
            {
                string t = i < items.Count ? items[i] : editText;
                int w = TextRenderer.MeasureText(t, Font).Width + Dpi.S(24);
                w = Math.Min(w, Width);
                if (x > 0 && x + w > Width) { x = 0; y += h + gap; }
                rects.Add(new Rectangle(x, y, w, h));
                x += w + gap;
            }
            Height = y + h;
            Invalidate();
        }

        int IndexAt(Point p) { for (int i = 0; i < rects.Count; i++) if (rects[i].Contains(p)) return i; return -1; }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            int i = IndexAt(e.Location);
            suppressClick = false;   // falls nach einem Ziehen kein Click kam (außerhalb losgelassen)
            if (e.Button == MouseButtons.Left && i >= 0 && i < items.Count) { pressIndex = i; pressPoint = e.Location; }
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (pressIndex >= 0 && e.Button == MouseButtons.Left && items.Count > 1)
            {
                var ds = SystemInformation.DragSize;
                if (!dragging && (Math.Abs(e.X - pressPoint.X) > ds.Width || Math.Abs(e.Y - pressPoint.Y) > ds.Height))
                {
                    dragging = true;
                    Capture = true;
                    Cursor = Cursors.SizeAll;
                }
                if (dragging)
                {
                    dragPos = e.Location;
                    dropSlot = SlotAt(e.Location);
                    Invalidate();
                    base.OnMouseMove(e);
                    return;
                }
            }
            int h = IndexAt(e.Location);
            if (h != hot) { hot = h; Cursor = h >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (dragging)
            {
                suppressClick = true;   // das folgende Click-Ereignis gehört zum Ziehen
                int from = pressIndex, to = dropSlot;
                EndDrag();
                if (to > from) to--;   // Einfügestelle hinter dem herausgenommenen Chip rückt eins nach vorn
                if (from >= 0 && to >= 0 && to != from)
                {
                    var name = items[from];
                    items.RemoveAt(from);
                    items.Insert(to, name);
                    Relayout();
                    if (OrderChanged != null) OrderChanged(new List<string>(items));
                }
            }
            pressIndex = -1;
            base.OnMouseUp(e);
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            if (dragging && !Capture) EndDrag();   // z. B. Fenster verliert den Fokus: Ziehen abbrechen
            base.OnMouseCaptureChanged(e);
        }

        void EndDrag()
        {
            dragging = false;
            dropSlot = -1;
            if (Capture) Capture = false;
            Cursor = Cursors.Default;
            Invalidate();
        }

        // Einfügestelle 0 … Anzahl: vor dem Chip, über dessen linker Hälfte die Maus steht (zeilenweise)
        int SlotAt(Point p)
        {
            int n = items.Count;
            if (n == 0) return 0;
            int gap = Dpi.S(6);
            // Zeile der Maus: die Chip-Zeile, in deren Höhe (inkl. Abstand) sie liegt; darüber/darunter = erste/letzte
            int rowTop = rects[0].Top;
            for (int k = 0; k < n; k++) if (p.Y >= rects[k].Top - gap / 2) rowTop = rects[k].Top;
            int slot = 0;
            for (int k = 0; k < n; k++)
                if (rects[k].Top < rowTop || (rects[k].Top == rowTop && rects[k].Left + rects[k].Width / 2 < p.X)) slot = k + 1;
            return slot;
        }

        protected override void OnMouseLeave(EventArgs e) { hot = -1; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            if (suppressClick) { suppressClick = false; base.OnMouseClick(e); return; }
            int i = IndexAt(e.Location);
            if (i >= 0 && i < items.Count) { if (ChipClicked != null) ChipClicked(items[i]); }
            else if (i == items.Count) { if (EditClicked != null) EditClicked(); }
            base.OnMouseClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Palette.PrepareBackground(this, g);
            float u = Dpi.F;
            for (int i = 0; i < rects.Count; i++)
            {
                var r = rects[i];
                bool isEdit = i == items.Count, isActive = !isEdit && items[i] == active;
                var rf = new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1);
                Color fill = isActive ? Palette.Accent : (i == hot ? Palette.SurfaceHover : Palette.Surface);
                using (var p = Palette.Round(rf, r.Height / 2f))
                {
                    using (var b = new SolidBrush(fill)) g.FillPath(b, p);
                    if (!isActive) using (var pen = new Pen(Palette.Border)) g.DrawPath(pen, p);
                }
                string t = isEdit ? editText : items[i];
                bool lifted = dragging && i == pressIndex;   // der gezogene Chip bleibt blass an seinem Platz
                Color textColor = isActive ? Palette.OnAccent : (isEdit ? Palette.ForeDim : Palette.Fore);
                if (lifted) textColor = Palette.Disabled;
                TextRenderer.DrawText(g, t, Font, r, textColor,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }

            if (!dragging || pressIndex < 0) return;
            // Einfügestelle: senkrechter Akzentstrich zwischen den Chips
            int n = items.Count, gap = Dpi.S(6);
            Rectangle anchor;
            float mx;
            if (dropSlot < n && (dropSlot == 0 || rects[dropSlot].Top == rects[dropSlot - 1].Top || dragPos.Y >= rects[dropSlot].Top - gap / 2))
            { anchor = rects[dropSlot]; mx = anchor.Left - gap / 2f; }
            else
            { anchor = rects[Math.Max(0, dropSlot - 1)]; mx = anchor.Right + gap / 2f; }
            using (var p = Palette.Round(new RectangleF(mx - 1.5f * u, anchor.Top + 2 * u, 3 * u, anchor.Height - 4 * u), 1.5f * u))
            using (var b = new SolidBrush(Palette.Accent)) g.FillPath(b, p);

            // gezogener Chip folgt der Maus (halbtransparent, mit Akzentrand)
            var src = rects[pressIndex];
            var dr = new RectangleF(dragPos.X - (pressPoint.X - src.X) + 0.5f, dragPos.Y - (pressPoint.Y - src.Y) + 0.5f, src.Width - 1, src.Height - 1);
            using (var p = Palette.Round(dr, src.Height / 2f))
            {
                using (var b = new SolidBrush(Color.FromArgb(225, Palette.SurfaceHover))) g.FillPath(b, p);
                using (var pen = new Pen(Palette.Accent, 1.5f * u)) g.DrawPath(pen, p);
            }
            TextRenderer.DrawText(g, items[pressIndex], Font, Rectangle.Round(dr), Palette.Fore,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    // Das Panel selbst: öffnet sich beim Rechtsklick neben dem Tray-Symbol, schließt beim Klick daneben
    class QuickPanel : ModernForm
    {
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hWnd);

        readonly Action<List<Command>> run;
        readonly Action<string> runSet;
        readonly Action<string> editSets;
        readonly Action openSettings, quit;

        readonly Tile tileMic, tileSound, tileCam;
        readonly ModernButton btnAll, btnSettings, btnQuit;
        readonly Label lblPlayback, lblMic, lblCam, lblSets, pctPlayback, pctMic;
        // Einzeiler "nicht gefunden" neben der Überschrift, wenn eine Gerätegruppe leer ist
        readonly Label noneCam, nonePlayback, noneMic;
        // Wiedergabe und Mikrofon: offene Liste (ein Klick) oder Auswahlfeld – je nach Einstellung "Geräteauswahl"
        readonly DeviceList lstPlayback, lstMic, lstCam;
        readonly ModernDropDown ddPlayback, ddMic, ddCam;
        readonly ModernSlider slPlayback, slMic;
        readonly ChipBar chips;
        readonly System.Windows.Forms.Timer sync;
        readonly List<int> separators = new List<int>();

        List<DeviceInfo> playback = new List<DeviceInfo>(), mics = new List<DeviceInfo>();
        List<CameraInfo> cams = new List<CameraInfo>();
        public DateTime HiddenAt = DateTime.MinValue;

        public QuickPanel(Action<List<Command>> run, Action<string> runSet, Action<string> editSets, Action openSettings, Action quit)
        {
            this.run = run;
            this.runSet = runSet;
            this.editSets = editSets;
            this.openSettings = openSettings;
            this.quit = quit;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            Text = "AV Tray";

            tileMic = new Tile { Icon = Glyph.Mic };
            tileSound = new Tile { Icon = Glyph.Speaker };
            tileCam = new Tile { Icon = Glyph.Camera };
            btnAll = new ModernButton();
            lblPlayback = HeaderLabel(); lblMic = HeaderLabel(); lblCam = HeaderLabel(); lblSets = HeaderLabel();
            pctPlayback = DimLabel(); pctMic = DimLabel();
            noneCam = DimLabel(); nonePlayback = DimLabel(); noneMic = DimLabel();
            pctPlayback.TextAlign = pctMic.TextAlign = ContentAlignment.MiddleRight;
            pctPlayback.AutoSize = pctMic.AutoSize = false;
            lstPlayback = new DeviceList(); lstMic = new DeviceList(); lstCam = new DeviceList();
            ddPlayback = new ModernDropDown(); ddMic = new ModernDropDown(); ddCam = new ModernDropDown();
            slPlayback = new ModernSlider(); slMic = new ModernSlider();
            chips = new ChipBar();
            btnSettings = new ModernButton();
            btnQuit = new ModernButton();
            Controls.AddRange(new Control[] { tileCam, tileSound, tileMic, btnAll, lblCam, lstCam, ddCam, lblPlayback, lstPlayback, ddPlayback, slPlayback, pctPlayback,
                lblMic, lstMic, ddMic, slMic, pctMic, noneCam, nonePlayback, noneMic, lblSets, chips, btnSettings, btnQuit });

            tileMic.Click += (s, e) => Do(Commands.MicToggle);
            tileSound.Click += (s, e) => Do(Commands.SoundToggle);
            tileCam.Click += (s, e) => Do(Commands.CamToggle);
            btnAll.Click += (s, e) => Do(Commands.AllToggle);
            lstPlayback.SelectedIndexChanged += (s, e) => UseDevice(playback, lstPlayback.SelectedIndex, Commands.PlaybackUse);
            lstMic.SelectedIndexChanged += (s, e) => UseDevice(mics, lstMic.SelectedIndex, Commands.MicUse);
            ddPlayback.SelectedIndexChanged += (s, e) => UseDevice(playback, ddPlayback.SelectedIndex, Commands.PlaybackUse);
            ddMic.SelectedIndexChanged += (s, e) => UseDevice(mics, ddMic.SelectedIndex, Commands.MicUse);
            EventHandler camChosen = (s, e) =>
            {
                var cmd = Cameras.ChoiceCommand(cams, s == lstCam ? lstCam.SelectedIndex : ddCam.SelectedIndex);
                if (cmd != null) RunAndRefresh(new List<Command> { cmd });
            };
            ddCam.SelectedIndexChanged += camChosen;
            lstCam.SelectedIndexChanged += camChosen;
            slPlayback.ValueChanged += (s, e) => SetVolume(EDataFlow.eRender, slPlayback, pctPlayback);
            slPlayback.ValueCommitted += (s, e) => VolumeFeedback.Play();   // erst nach dem Einstellen – in der neuen Lautstärke
            slMic.ValueChanged += (s, e) => SetVolume(EDataFlow.eCapture, slMic, pctMic);
            chips.ChipClicked += name => { runSet(name); RefreshState(true); };
            chips.EditClicked += () => { Hide(); editSets(Profiles.LastApplied); };
            chips.OrderChanged += names => { Profiles.SetOrder(names); RefreshState(true); };
            btnSettings.Click += (s, e) => { Hide(); openSettings(); };
            btnQuit.Click += (s, e) => quit();
            Deactivate += (s, e) =>
            {
                if (ddPlayback.DroppedDown || ddMic.DroppedDown || ddCam.DroppedDown) return;   // Auswahlliste offen
                HidePanel();
            };
            KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) HidePanel(); };

            sync = new System.Windows.Forms.Timer { Interval = 1000 };
            sync.Tick += (s, e) => { if (Visible) RefreshState(false); };
            sync.Start();
            FormClosed += (s, e) => sync.Dispose();
        }

        Label DimLabel() { return new Label { Tag = "dim", AutoSize = true }; }

        // Abschnittsüberschrift (Wiedergabe, Mikrofon, Kamera, Sets): fett in voller Textfarbe
        Label HeaderLabel() { return new Label { AutoSize = true, UseMnemonic = false, Font = new Font(Font.FontFamily, 10.5f, FontStyle.Bold) }; }

        // Das Panel ordnet sich selbst in Bildschirm-Pixeln an (keine nachträgliche Skalierung)
        protected override bool ScaleOnLoad { get { return false; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ClassStyle |= 0x00020000;   // CS_DROPSHADOW
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.RoundCorners(Handle);
        }

        void Do(string type) { RunAndRefresh(new List<Command> { new Command(type) }); }

        void RunAndRefresh(List<Command> cmds)
        {
            run(cmds);
            RefreshState(true);
        }

        void UseDevice(List<DeviceInfo> list, int i, string type)
        {
            if (i >= 0 && i < list.Count) RunAndRefresh(new List<Command> { new Command(type, list[i].Id, list[i].Name) });
        }

        void SetVolume(EDataFlow flow, ModernSlider sl, Label pct)
        {
            pct.Text = sl.Value + " %";
            string id = Audio.GetDefaultId(flow);
            if (id != null) Audio.SetVolumePercent(id, sl.Value);
        }

        public void ShowNearTray()
        {
            RefreshState(true);
            LayoutPanel();
            PositionWindow();
            Show();
            Activate();
            SetForegroundWindow(Handle);
        }

        void HidePanel()
        {
            if (!Visible) return;
            HiddenAt = DateTime.Now;
            Hide();
        }

        // Neben dem Infobereich: bei Taskleiste unten/oben rechtsbündig, links/rechts neben der Taskleiste
        public override void PositionWindow()
        {
            var cur = Cursor.Position;
            var scr = Screen.FromPoint(cur);
            var wa = scr.WorkingArea;
            var b = scr.Bounds;
            int m = Dpi.S(12);
            int x = wa.Right - Width - m, y = wa.Bottom - Height - m;
            if (wa.Top > b.Top) y = wa.Top + m;                                       // Taskleiste oben
            if (wa.Left > b.Left) { x = wa.Left + m; y = Math.Max(wa.Top + m, Math.Min(cur.Y - Height / 2, wa.Bottom - Height - m)); }
            else if (wa.Right < b.Right) { x = wa.Right - Width - m; y = Math.Max(wa.Top + m, Math.Min(cur.Y - Height / 2, wa.Bottom - Height - m)); }
            Location = new Point(x, y);
        }

        // Inhalte und Zustände aktualisieren; full = auch Gerätelisten und Sets neu laden
        public void RefreshState(bool full)
        {
            int t, m;
            Audio.GetMicMuteState(out t, out m);
            bool micsOn = m < t;
            tileMic.Caption = L.T("qp.mics");
            tileMic.State = t == 0 ? L.T("note.noMic") : L.T(micsOn ? "qp.state.on" : "qp.state.muted");
            tileMic.On = micsOn;
            tileMic.Live = LiveUse.Mic;
            Audio.GetMuteState(EDataFlow.eRender, out t, out m);
            bool soundOn = m < t;
            tileSound.Caption = L.T("qp.sound");
            tileSound.State = t == 0 ? L.T("note.noPlayback") : L.T(soundOn ? "qp.state.on" : "qp.state.muted");
            tileSound.On = soundOn;
            bool camsOn = Settings.CameraControl && Camera.IsOn && Cameras.Cached().Count > 0;
            tileCam.Caption = L.T("qp.cams");
            tileCam.State = Cameras.Cached().Count == 0 ? L.T("menu.noCamera") : L.T(camsOn ? "qp.state.on" : "qp.state.off");
            tileCam.On = camsOn;
            tileCam.Live = LiveUse.Cam;
            tileMic.Invalidate(); tileSound.Invalidate(); tileCam.Invalidate();

            btnAll.Text = L.T(micsOn || soundOn || camsOn ? "qp.allOff" : "qp.allOn");
            btnAll.Invalidate();

            if (full)
            {
                lblPlayback.Text = L.T("qp.playback");
                lblMic.Text = L.T("qp.mic");
                lblCam.Text = L.T("qp.camera");
                lblSets.Text = L.T("qp.sets");
                noneCam.Text = nonePlayback.Text = noneMic.Text = L.T("qp.notFound");
                btnSettings.Text = L.T("qp.settings");
                btnQuit.Text = L.T("qp.quit");
                int before = playback.Count + mics.Count + cams.Count;
                if (!ddPlayback.DroppedDown) playback = FillDevices(lstPlayback, ddPlayback, EDataFlow.eRender, slPlayback);
                if (!ddMic.DroppedDown) mics = FillDevices(lstMic, ddMic, EDataFlow.eCapture, slMic);
                // Gerät angesteckt/abgezogen: Listen werden höher/niedriger
                if (!ddCam.DroppedDown) FillCameras();
                if (Visible && playback.Count + mics.Count + cams.Count != before) { LayoutPanel(); PositionWindow(); }
                var names = Profiles.Load().ConvertAll(p => p.Name);
                chips.SetItems(names, Profiles.LastApplied, L.T(names.Count == 0 ? "qp.newSet" : "qp.editSets"));
            }
            if (!slPlayback.Dragging) LoadVolume(EDataFlow.eRender, slPlayback, pctPlayback);
            if (!slMic.Dragging) LoadVolume(EDataFlow.eCapture, slMic, pctMic);
        }

        List<DeviceInfo> FillDevices(DeviceList lst, ModernDropDown dd, EDataFlow flow, ModernSlider sl)
        {
            var list = Audio.List(flow);
            var full = list.ConvertAll(d => d.Name);
            var names = DeviceNames.Short(full);   // ohne Windows-Zusatz in Klammern; voller Name als Tooltip
            int idx = list.FindIndex(d => d.IsDefault);
            if (list.Count == 0) { names.Add(L.T("common.noDevice")); idx = 0; }
            lst.Tips = full;
            lst.SetItems(names, Math.Max(0, idx));
            dd.SetItems(names, Math.Max(0, idx));
            lst.Enabled = dd.Enabled = sl.Enabled = list.Count > 0;
            return list;
        }

        void FillCameras()
        {
            cams = Cameras.List();
            var names = Cameras.ChoiceNames(cams);
            int idx = Cameras.ChoiceIndex(cams);
            if (cams.Count == 0) { names.Add(L.T("menu.noCamera")); idx = 0; }
            lstCam.SetItems(names, idx);                 // Liste: nichts markiert, wenn die Kameras aus sind
            ddCam.SetItems(names, idx >= 0 ? idx : cams.Count > 1 ? 1 : 0);   // Kameras aus: erste Kamera zeigen, nicht "Alle"
            lstCam.Enabled = ddCam.Enabled = cams.Count > 1;   // Auswahl nur sinnvoll bei mehreren Kameras
        }

        void LoadVolume(EDataFlow flow, ModernSlider sl, Label pct)
        {
            string id = Audio.GetDefaultId(flow);
            if (id == null) { pct.Text = "–"; return; }
            sl.SetValueSilently(Audio.GetVolumePercent(id));
            pct.Text = sl.Value + " %";
        }

        // Anordnung in Bildschirm-Pixeln
        void LayoutPanel()
        {
            int pad = Dpi.S(16), W = Dpi.S(360), cw = W - 2 * pad, gap = Dpi.S(8);
            int y = pad;
            // Kamerasteuerung aus: keine Kamera-Kachel/-Auswahl, kein "Kameras + Mikros"; zwei breitere Kacheln
            bool cam = Settings.CameraControl;
            bool lists = Settings.DeviceListsPanel;
            tileCam.Visible = lblCam.Visible = cam;
            lstCam.Visible = cam && lists;
            ddCam.Visible = cam && !lists;
            int th = Dpi.S(78);
            if (cam)
            {
                int tw = (cw - 2 * gap) / 3;
                tileCam.SetBounds(pad, y, tw, th);
                tileSound.SetBounds(pad + tw + gap, y, tw, th);
                tileMic.SetBounds(pad + 2 * (tw + gap), y, cw - 2 * (tw + gap), th);
            }
            else
            {
                int tw = (cw - gap) / 2;
                tileSound.SetBounds(pad, y, tw, th);
                tileMic.SetBounds(pad + tw + gap, y, cw - tw - gap, th);
            }
            y += th + gap;
            // "Kameras + Mikros aus" gibt es hier nicht mehr (als Befehl für Sets/Klicks/Tastenkürzel weiterhin)
            int bh = Dpi.S(32);
            btnAll.SetBounds(pad, y, cw, bh);
            y += bh;

            separators.Clear();
            y += Dpi.S(14); separators.Add(y); y += Dpi.S(12);

            // leere Gruppe: nur Überschrift + "nicht gefunden", keine Liste, kein Regler
            bool noCam = cams.Count == 0, noPlayback = playback.Count == 0, noMic = mics.Count == 0;
            lstPlayback.Visible = lists && !noPlayback; ddPlayback.Visible = !lists && !noPlayback;
            lstMic.Visible = lists && !noMic; ddMic.Visible = !lists && !noMic;
            slPlayback.Visible = pctPlayback.Visible = !noPlayback;
            slMic.Visible = pctMic.Visible = !noMic;
            if (noCam) lstCam.Visible = ddCam.Visible = false;
            noneCam.Visible = cam && noCam; nonePlayback.Visible = noPlayback; noneMic.Visible = noMic;
            // leere Gruppen ("… nicht gefunden") zusammen oben, danach die Gruppen mit Geräten (je Reihenfolge Kamera, Ton, Mikro)
            if (cam && noCam) y = NoneLine(lblCam, noneCam, pad, cw, y);
            if (noPlayback) y = NoneLine(lblPlayback, nonePlayback, pad, cw, y);
            if (noMic) y = NoneLine(lblMic, noneMic, pad, cw, y);
            bool first = true;
            if (cam && !noCam)
            {
                lblCam.Location = new Point(pad, y);
                y += lblCam.PreferredHeight + Dpi.S(4);
                int ch = lists ? lstCam.PreferredRowsHeight : Dpi.S(32);
                (lists ? (Control)lstCam : ddCam).SetBounds(pad, y, cw, ch);
                y += ch + Dpi.S(6);
                first = false;
            }
            if (!noPlayback)
            {
                y = Section(lblPlayback, lists ? (Control)lstPlayback : ddPlayback, slPlayback, pctPlayback, pad, cw, y);
                first = false;
            }
            if (!noMic) y = Section(lblMic, lists ? (Control)lstMic : ddMic, slMic, pctMic, pad, cw, first ? y : y + Dpi.S(6));

            y += Dpi.S(14); separators.Add(y); y += Dpi.S(12);
            lblSets.Location = new Point(pad, y);
            y += lblSets.PreferredHeight + Dpi.S(6);
            chips.SetBounds(pad, y, cw, Dpi.S(28));
            chips.Relayout();
            y += chips.Height;

            y += Dpi.S(14); separators.Add(y); y += Dpi.S(10);
            int fw = Dpi.S(130);
            btnSettings.SetBounds(pad, y, fw, bh);
            btnQuit.SetBounds(W - pad - Dpi.S(100), y, Dpi.S(100), bh);
            y += bh + pad;
            ClientSize = new Size(W, y);
            Invalidate();
        }

        // Überschrift mit grauem "nicht gefunden" daneben – auf derselben Grundlinie. Beide Labels zeichnen ab ihrer
        // Oberkante, die Grundlinie liegt also Oberkante + Ascent (aus GDI, wie es tatsächlich gerastert wird).
        // (Unterkanten bündig war 1 px zu tief: Ascent und Zeilenhöhe runden unterschiedlich.)
        // "nicht gefunden" rechtsbündig – schließt rechts mit der Prozentangabe der Regler ab
        int NoneLine(Label lbl, Label none, int pad, int cw, int y)
        {
            lbl.Location = new Point(pad, y);
            // feste Breite + rechtsbündig wie die Prozentangabe (AutoSize-Breite enthielt Innenabstand: endete 4 px zu früh)
            none.AutoSize = false;
            none.TextAlign = ContentAlignment.TopRight;
            int nw = Math.Max(none.PreferredWidth, cw / 2);
            none.SetBounds(pad + cw - nw, y + FontMetrics.Ascent(lbl.Font) - FontMetrics.Ascent(none.Font), nw, none.PreferredHeight);
            return y + lbl.PreferredHeight + Dpi.S(8);
        }

        int Section(Label lbl, Control dd, ModernSlider sl, Label pct, int pad, int cw, int y)
        {
            lbl.Location = new Point(pad, y);
            y += lbl.PreferredHeight + Dpi.S(4);
            var lst = dd as DeviceList;
            int lh = lst != null ? lst.PreferredRowsHeight : Dpi.S(32);
            dd.SetBounds(pad, y, cw, lh);
            y += lh + Dpi.S(4);
            int pw = Dpi.S(48);
            sl.SetBounds(pad - Dpi.S(2), y, cw - pw, Dpi.S(28));
            pct.SetBounds(pad + cw - pw, y, pw, Dpi.S(28));
            return y + Dpi.S(28);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var pen = new Pen(Palette.Border))
                foreach (int y in separators) e.Graphics.DrawLine(pen, Dpi.S(16), y, ClientSize.Width - Dpi.S(16), y);
            if (!Theme.IsWin11)
                using (var pen = new Pen(Palette.BorderStrong)) e.Graphics.DrawRectangle(pen, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
        }
    }

    // Rückmeldeton beim Ändern der Lautstärke (wie bei Windows). Der "Plopp" wird im Programm berechnet –
    // keine fremde Tondatei: kurzer Sinus mit fallender Tonhöhe und schnellem Ausklingen.
    static class VolumeFeedback
    {
        static System.Media.SoundPlayer pop;
        static DateTime last = DateTime.MinValue;

        public static void Play() { Play(Settings.VolumeSound); }

        public static void Play(string mode)
        {
            if (mode == Settings.VolumeSoundOff) return;
            if ((DateTime.Now - last).TotalMilliseconds < 120) return;   // Mausrad: nicht jeden Schritt
            last = DateTime.Now;
            try
            {
                if (mode == Settings.VolumeSoundWindows) { System.Media.SystemSounds.Beep.Play(); return; }
                if (pop == null) pop = new System.Media.SoundPlayer(new MemoryStream(MakePop()));
                pop.Play();   // asynchron
            }
            catch (Exception) { }
        }

        static byte[] MakePop()
        {
            const int rate = 44100;
            int n = rate * 70 / 1000;   // 70 ms
            var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + n * 2); w.Write(Encoding.ASCII.GetBytes("WAVE"));
            w.Write(Encoding.ASCII.GetBytes("fmt ")); w.Write(16); w.Write((short)1); w.Write((short)1);
            w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
            w.Write(Encoding.ASCII.GetBytes("data")); w.Write(n * 2);
            double phase = 0;
            for (int i = 0; i < n; i++)
            {
                double t = i / (double)rate;
                double f = 520 + 480 * Math.Exp(-t / 0.012);                     // Tonhöhe fällt schnell ab
                phase += 2 * Math.PI * f / rate;
                double env = (1 - Math.Exp(-t / 0.0015)) * Math.Exp(-t / 0.016);  // weicher Einsatz, kurzes Ausklingen
                w.Write((short)(Math.Sin(phase) * env * 0.55 * short.MaxValue));
            }
            w.Flush();
            return ms.ToArray();
        }
    }

    // Autostart über den Run-Schlüssel der Registry
    static class Autostart
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RunValue = "AVTrayController";

        // Älterer Eintrag (ohne --autostart, z. B. vom Installer bis 1.0.0) für diese EXE: Kennzeichen ergänzen
        public static void AddMissingArg()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(RunKey))
                {
                    var v = k == null ? null : k.GetValue(RunValue) as string;
                    if (v == null || v.IndexOf(Program.AutostartArg, StringComparison.OrdinalIgnoreCase) >= 0) return;
                    if (v.IndexOf(Application.ExecutablePath, StringComparison.OrdinalIgnoreCase) < 0) return;
                }
                Enabled = true;   // schreibt den Eintrag mit Kennzeichen neu
            }
            catch (Exception) { }
        }

        public static bool Enabled
        {
            get
            {
                using (var k = Registry.CurrentUser.OpenSubKey(RunKey))
                    return k != null && k.GetValue(RunValue) != null;
            }
            set
            {
                using (var k = Registry.CurrentUser.OpenSubKey(RunKey, true))
                {
                    if (k == null) return;
                    // --autostart: läuft das Programm schon, beendet sich dieser Start still (keine Meldung beim Anmelden)
                    if (value) k.SetValue(RunValue, "\"" + Application.ExecutablePath + "\" " + Program.AutostartArg);
                    else k.DeleteValue(RunValue, false);
                }
            }
        }
    }

    // Stil des Rechtsklick-Fensters
    static class TrayStyle
    {
        public const string Panel = "panel", Menu = "menu";
        public static string Current
        {
            get { return Settings.Get("TrayStyle", Menu); }   // Standard Kompaktansicht (Andi, 23.12.2026)
            set { Settings.Put("TrayStyle", value); }
        }
    }

    // ======================= Tray-Symbole =======================

    // Welche Symbole angezeigt werden, in welchem Stil, mit Live-Warnung
    static class TrayIcons
    {
        // "app" ist das eigene Symbol der Anwendung: immer sichtbar, Linksklick frei belegbar
        public const string App = "app", Mic = "mic", Sound = "sound", Cam = "cam";
        // Reihenfolge überall gleich: Kamera, Ton/Wiedergabe, Mikrofon
        public static readonly string[] All = { App, Cam, Sound, Mic };
        public static readonly string[] Devices = { Cam, Sound, Mic };
        // Voreinstellung: nur das App-Symbol, Geräte-Symbole blendet man bei Bedarf ein (Andi, 23.12.2026)
        const string DefaultIcons = "";

        public static List<string> Enabled
        {
            get
            {
                string v = "," + Settings.Get("TrayIcons", DefaultIcons) + ",";
                var list = new List<string> { App };
                foreach (var k in Devices)
                    if (v.Contains("," + k + ",") && (k != Cam || Settings.CameraControl)) list.Add(k);
                return list;
            }
            set
            {
                var list = value.FindAll(k => k != App);
                // Kamerasteuerung aus: bisherige Wahl für das Kamera-Symbol behalten
                if (!Settings.CameraControl && ("," + Settings.Get("TrayIcons", DefaultIcons) + ",").Contains("," + Cam + ",") && !list.Contains(Cam))
                    list.Add(Cam);
                Settings.Put("TrayIcons", string.Join(",", list.ToArray()));
            }
        }

        // Symbolstil: wie Windows (weiß bzw. dunkel) / farbig in der Windows-Akzentfarbe mit leichtem Verlauf
        public const string LookWindows = "windows", LookColor = "color";
        public static readonly string[] Looks = { LookWindows, LookColor };

        public static string Look
        {
            get
            {
                string v = Settings.Get("IconLook", null);
                if (v == null) v = Settings.Get("IconAccentMark", "0") == "1" ? LookColor : LookWindows;   // ältere Einstellung
                if (v == "mark" || v == "pixel") v = LookColor;   // Akzentstrich bzw. Pixel-Symbole gibt es nicht mehr
                return Array.IndexOf(Looks, v) >= 0 ? v : LookWindows;
            }
            set { Settings.Put("IconLook", value); }
        }

        public static bool Colored { get { return Look == LookColor; } }

        // Farbiger Stil: Effekt (einfarbig, Verlauf, Glanz, starker Glanz) und Farbe ("accent" = Windows-Akzentfarbe oder #RRGGBB)
        public const string EffectFlat = "flat", EffectGradient = "gradient", EffectGloss = "gloss", EffectGlossStrong = "glossStrong";
        // Verlauf und starker Glanz entfernt (sahen kaum anders aus als Glanz) – alte Werte werden als Glanz gelesen
        public static readonly string[] Effects = { EffectFlat, EffectGloss };

        public static string Effect
        {
            get { string v = Settings.Get("IconEffect", EffectGloss); return Array.IndexOf(Effects, v) >= 0 ? v : EffectGloss; }
            set { Settings.Put("IconEffect", value); }
        }

        public const string ColorAccent = "accent";

        public static string ColorSetting
        {
            get { return Settings.Get("IconColor", ColorAccent); }
            set { Settings.Put("IconColor", value); }
        }

        // zuletzt gewählte eigene Farbe (#RRGGBB), bleibt im Feld "Eigene Farbe", auch wenn eine Vorgabe gewählt ist
        public static string CustomColor
        {
            get { string v = Settings.Get("IconColorCustom", null); if (v != null) return v; v = ColorSetting; return v != ColorAccent ? v : null; }
            set { Settings.Put("IconColorCustom", value); }
        }

        public static Color IconColor
        {
            get
            {
                string v = ColorSetting;
                if (v != null && v.Length == 7 && v[0] == '#')
                    try { return ColorTranslator.FromHtml(v); } catch (Exception) { }
                return Palette.AccentBase;   // Windows-Akzentfarbe (Grundfarbe), folgt Änderungen in Windows
            }
        }

        public static bool LiveWarning
        {
            get { return Settings.Get("LiveWarning", "1") == "1"; }
            set { Settings.Put("LiveWarning", value ? "1" : "0"); }
        }

        // Statusmeldung, sobald eine App beginnt, Kamera oder Mikrofon zu benutzen
        public static bool LiveMessages
        {
            get { return Settings.Get("LiveMessages", "1") == "1"; }
            set { Settings.Put("LiveMessages", value ? "1" : "0"); }
        }

        // "Nicht mehr anzeigen": Hinweis auch beim Einschalten weiterer Symbole unterdrücken
        public static bool HintDisabled
        {
            get { return Settings.Get("TrayHintOff", "0") == "1"; }
            set { Settings.Put("TrayHintOff", value ? "1" : "0"); }
        }

        public static bool HintShown
        {
            get { return Settings.Get("TrayHintShown", "0") == "1"; }
            set { Settings.Put("TrayHintShown", value ? "1" : "0"); }
        }

        // App-Symbol: der bisherige allgemeine Linksklick; Geräte-Symbole: eigener Linksklick
        public static string LeftClickTrigger(string kind) { return kind == App ? Bindings.LeftClick : Bindings.LeftClick + "." + kind; }
    }

    // Erkennt, ob eine App gerade Mikrofon bzw. Kamera benutzt (Windows protokolliert das je App)
    // Wird Mikrofon/Kamera gerade von einer App benutzt?
    // Mikrofon: aktive Aufnahme-Sitzungen über Core Audio (zuverlässig, auch bei stummem Mikro).
    // Kamera (und zusätzlich Mikrofon): Nutzungsprotokoll von Windows in HKCU und HKLM.
    static class LiveUse
    {
        const string Base = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\";

        // Zuletzt ermittelter Zustand (vom Tray aktualisiert, vom Panel und Menü angezeigt)
        public static volatile bool Mic, Cam;

        public static bool InUse(string capability)   // "microphone" oder "webcam"
        {
            if (capability == "microphone") return Audio.CaptureSessionActive();
            // Neuere Windows-11-Versionen schreiben das Nutzungsprotokoll nicht mehr in die Registry:
            // dort meldet Media Foundation, welche Programme gerade von einer Kamera streamen
            if (CameraMonitor.Available) return CameraMonitor.Streaming;
            return InRegistry(Registry.CurrentUser, capability) || InRegistry(Registry.LocalMachine, capability);
        }

        public static void Shutdown() { CameraMonitor.Stop(); }

        static bool InRegistry(RegistryKey hive, string capability)
        {
            try
            {
                using (var k = hive.OpenSubKey(Base + capability))
                    return k != null && Scan(k, 0);
            }
            catch (Exception) { return false; }
        }

        static long ToLong(object v)
        {
            if (v is long) return (long)v;
            if (v is int) return (int)v;
            if (v is byte[] && ((byte[])v).Length >= 8) return BitConverter.ToInt64((byte[])v, 0);
            return 0;
        }

        static bool Scan(RegistryKey k, int depth)
        {
            foreach (var name in k.GetSubKeyNames())
            {
                using (var sub = k.OpenSubKey(name))
                {
                    if (sub == null) continue;
                    long start = ToLong(sub.GetValue("LastUsedTimeStart"));
                    long stop = ToLong(sub.GetValue("LastUsedTimeStop"));
                    // läuft: Start gesetzt und kein (neueres) Ende – je nach Windows-Version ist das Ende 0, fehlt oder ist älter
                    if (start > 0 && (stop == 0 || start > stop)) return true;
                    if (depth == 0 && name == "NonPackaged" && Scan(sub, 1)) return true;
                }
            }
            return false;
        }
    }

    // ======================= Kamera-Aktivität (Media Foundation)
    [ComImport, Guid("d0cef145-b3f4-4340-a2e5-7a5080ca05cb"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMFSensorActivityMonitor
    {
        void Start();
        void Stop();
    }

    [ComImport, Guid("de5072ee-dbe3-46dc-8a87-b6f631194751"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMFSensorActivitiesReportCallback
    {
        [PreserveSig] int OnActivitiesReport(IMFSensorActivitiesReport report);
    }

    [ComImport, Guid("683f7a5e-4a19-43cd-b1a9-dbf4ab3f7777"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMFSensorActivitiesReport
    {
        uint GetCount();
        IMFSensorActivityReport GetActivityReport(uint index);
    }

    [ComImport, Guid("3e8c4be1-a8c2-4528-90de-2851bde5fead"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMFSensorActivityReport
    {
        void GetFriendlyName(IntPtr friendlyName, uint cchFriendlyName, out uint cchWritten);
        void GetSymbolicLink(IntPtr symbolicLink, uint cchSymbolicLink, out uint cchWritten);
        uint GetProcessCount();
        IMFSensorProcessActivity GetProcessActivity(uint index);
    }

    [ComImport, Guid("39dc7f4a-b141-4719-813c-a7f46162a2b8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMFSensorProcessActivity
    {
        uint GetProcessId();
        [return: MarshalAs(UnmanagedType.Bool)] bool GetStreamingState();
    }

    // Windows meldet per Rückruf, welche Prozesse gerade von welcher Kamera streamen
    // (auch für Store-Apps wie die Windows-Kamera). Nur echtes Streamen zählt – kurzes
    // Öffnen zum Auflisten der Geräte (Browser, Explorer) nicht.
    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    class CameraMonitor : IMFSensorActivitiesReportCallback
    {
        [DllImport("mfplat.dll")] static extern int MFStartup(uint version, uint flags);
        [DllImport("mfplat.dll")] static extern int MFShutdown();
        [DllImport("mfsensorgroup.dll")]
        static extern int MFCreateSensorActivityMonitor(IMFSensorActivitiesReportCallback callback, out IMFSensorActivityMonitor monitor);

        static CameraMonitor instance;
        static IMFSensorActivityMonitor monitor;
        static bool tried, available;
        static volatile bool streaming;
        static readonly uint self = (uint)Process.GetCurrentProcess().Id;

        public static bool Available { get { Init(); return available; } }
        public static bool Streaming { get { return streaming; } }

        static void Init()
        {
            if (tried) return;
            tried = true;
            try
            {
                if (MFStartup(0x00020070 /* MF_VERSION */, 0) < 0) return;
                instance = new CameraMonitor();
                IMFSensorActivityMonitor m;
                if (MFCreateSensorActivityMonitor(instance, out m) < 0 || m == null) { MFShutdown(); return; }
                m.Start();
                monitor = m;
                available = true;
            }
            catch (Exception) { available = false; }   // ältere Windows-Versionen ohne diese Schnittstelle
        }

        public static void Stop()
        {
            if (monitor == null) return;
            try { monitor.Stop(); Marshal.ReleaseComObject(monitor); MFShutdown(); } catch (Exception) { }
            monitor = null;
            available = false;
        }

        // Jeder Bericht ist eine Momentaufnahme aller Kameras mit Zugriffen
        public int OnActivitiesReport(IMFSensorActivitiesReport report)
        {
            bool any = false;
            try
            {
                uint count = report.GetCount();
                for (uint i = 0; i < count && !any; i++)
                {
                    IMFSensorActivityReport r = null;
                    try
                    {
                        r = report.GetActivityReport(i);
                        uint procs = r.GetProcessCount();
                        for (uint j = 0; j < procs && !any; j++)
                        {
                            IMFSensorProcessActivity a = null;
                            try
                            {
                                a = r.GetProcessActivity(j);
                                if (a.GetStreamingState() && a.GetProcessId() != self) any = true;
                            }
                            catch (Exception) { }
                            finally { if (a != null) Marshal.ReleaseComObject(a); }
                        }
                    }
                    catch (Exception) { }
                    finally { if (r != null) Marshal.ReleaseComObject(r); }
                }
                streaming = any;
            }
            catch (Exception) { }
            finally { if (report != null) Marshal.ReleaseComObject(report); }
            return 0;
        }
    }

    // Zeichnet die Tray-Symbole (Mikrofon, Ton, Kamera) in drei Stilen, mit optionalem Live-Punkt
    static class IconRenderer
    {
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr hIcon);
        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr CreateFont(int height, int width, int escapement, int orientation, int weight, uint italic, uint underline,
            uint strikeOut, uint charSet, uint outPrecision, uint clipPrecision, uint quality, uint pitchAndFamily, string face);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] static extern int SetBkMode(IntPtr hdc, int mode);
        [DllImport("gdi32.dll")] static extern int SetTextColor(IntPtr hdc, int color);
        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] static extern bool TextOut(IntPtr hdc, int x, int y, string text, int length);

        // Eigenes HICON aus unveränderten BGRA-Pixeln. Bitmap.GetHicon() verrechnet die Farbe vorab mit der
        // Deckkraft, Windows beim Zeichnen noch einmal – halbtransparente Kanten werden dadurch grau und fransig.
        [StructLayout(LayoutKind.Sequential)]
        struct BITMAPINFOHEADER
        {
            public int biSize, biWidth, biHeight;
            public short biPlanes, biBitCount;
            public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct ICONINFO { public bool fIcon; public int xHotspot, yHotspot; public IntPtr hbmMask, hbmColor; }
        [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFOHEADER bmi, uint usage, out IntPtr bits, IntPtr section, uint offset);
        [DllImport("gdi32.dll")] static extern IntPtr CreateBitmap(int width, int height, uint planes, uint bitCount, byte[] bits);
        [DllImport("user32.dll")] static extern IntPtr CreateIconIndirect(ref ICONINFO info);

        public static IntPtr CreateAlphaIcon(Bitmap bmp)
        {
            int w = bmp.Width, h = bmp.Height;
            var bmi = new BITMAPINFOHEADER { biSize = 40, biWidth = w, biHeight = -h, biPlanes = 1, biBitCount = 32 };   // von oben nach unten
            IntPtr bits;
            IntPtr color = CreateDIBSection(IntPtr.Zero, ref bmi, 0, out bits, IntPtr.Zero, 0);
            if (color == IntPtr.Zero) return bmp.GetHicon();
            var data = bmp.LockBits(new Rectangle(0, 0, w, h), System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            var row = new byte[w * 4];
            for (int y = 0; y < h; y++)
            {
                Marshal.Copy(new IntPtr(data.Scan0.ToInt64() + (long)y * data.Stride), row, 0, row.Length);
                Marshal.Copy(row, 0, new IntPtr(bits.ToInt64() + (long)y * w * 4), row.Length);
            }
            bmp.UnlockBits(data);
            IntPtr mask = CreateBitmap(w, h, 1, 1, new byte[((w + 15) / 16) * 2 * h]);   // leer: Deckkraft kommt aus dem Alphakanal
            var info = new ICONINFO { fIcon = true, hbmMask = mask, hbmColor = color };
            IntPtr icon = CreateIconIndirect(ref info);
            DeleteObject(color);
            DeleteObject(mask);
            return icon != IntPtr.Zero ? icon : bmp.GetHicon();
        }

        static readonly Dictionary<string, Icon> cache = new Dictionary<string, Icon>();

        // Taskleiste hell oder dunkel (unabhängig von der App-Darstellung)
        public static bool TaskbarDark
        {
            get
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    object v = k == null ? null : k.GetValue("SystemUsesLightTheme");
                    return !(v is int) || (int)v == 0;
                }
            }
        }

        public static Icon Get(string kind, bool on, bool live) { return Get(kind, on, live, 3); }

        // level: Lautstärkestufe 0–3 fürs Ton-Symbol (Schallwellen wie beim Windows-Lautsprecher)
        public static Icon Get(string kind, bool on, bool live, int level)
        {
            int size = SystemInformation.SmallIconSize.Width;
            bool dark = TaskbarDark;
            bool colored = TrayIcons.Colored;
            string key = kind + "|" + on + "|" + live + "|" + level + "|" + dark + "|" + size + "|" +
                         (colored ? TrayIcons.IconColor.ToArgb() + "|" + TrayIcons.Effect : "-");
            Icon icon;
            if (cache.TryGetValue(key, out icon)) return icon;
            using (var bmp = Render(kind, on, live, dark, size, level))
            {
                IntPtr h = CreateAlphaIcon(bmp);
                using (var tmp = Icon.FromHandle(h)) icon = (Icon)tmp.Clone();
                DestroyIcon(h);
            }
            cache[key] = icon;
            return icon;
        }

        // Systemschrift für Symbole (dieselbe wie bei WLAN, Lautstärke und OneDrive im Infobereich)
        static string iconFont;
        static string IconFont
        {
            get
            {
                if (iconFont == null)
                {
                    iconFont = "";
                    foreach (var name in new[] { "Segoe Fluent Icons", "Segoe MDL2 Assets" })
                        using (var f = new Font(name, 12f))
                            if (string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase)) { iconFont = name; break; }
                }
                return iconFont;
            }
        }

        // Einheitlicher Stil wie die Windows-Symbole: weiß bzw. dunkel, durchgestrichen = aus, roter Punkt = wird benutzt
        // Stil "Farbig": Symbol in der Windows-Akzentfarbe, leichter Verlauf von oben (heller) nach unten (kräftiger)
        public static Bitmap Render(string kind, bool on, bool live, bool dark, int size) { return Render(kind, on, live, dark, size, 3); }

        public static Bitmap Render(string kind, bool on, bool live, bool dark, int size, int level)
        {
            bool colored = TrayIcons.Colored;
            Bitmap bmp;
            if (kind == TrayIcons.App) bmp = RenderAppIcon(dark, size);
            else if (FluentIcons.Available || IconFont.Length > 0) bmp = RenderFont(kind, on, live && !colored, dark, size, level);
            else bmp = RenderDrawn(kind, on, live && !colored, dark, size);
            if (colored)
            {
                Tint(bmp, dark);
                if (live) DrawLiveDot(bmp);   // roter Punkt nach dem Einfärben, damit er rot bleibt
            }
            else if (kind == TrayIcons.App && live) DrawLiveDot(bmp);
            return bmp;
        }

        // Gewählte Farbe an die Taskleiste anpassen, damit sie lesbar bleibt: auf dunkler Taskleiste mindestens
        // mittelhell, auf heller höchstens dunkel (gemessen an der wahrgenommenen Helligkeit)
        static float Lum(Color c) { return (0.2126f * c.R + 0.7152f * c.G + 0.0722f * c.B) / 255f; }

        // Farbe für die Taskleiste lesbar machen. Dunkle Taskleiste: zu dunkle Farben aufhellen – über die Helligkeit
        // im Farbkreis (HSL), Sättigung bleibt. Vorher wurde mit Weiß gemischt, dabei wurde z. B. Dunkelrot (#A51818)
        // zu blassem Rosa (#C46C6C) – gewählt und angezeigt sahen ganz verschieden aus. Ziel jetzt 0,30 statt 0,50.
        static Color Adapt(Color c, bool dark)
        {
            float lum = Lum(c);
            // Windows-Akzentfarbe: die Abstufung, die Windows selbst auf hellem bzw. dunklem Grund benutzt
            if (TrayIcons.ColorSetting == TrayIcons.ColorAccent) return Palette.AccentFor(dark);
            if (dark && lum < 0.30f)
            {
                float h, sat, l;
                ToHsl(c, out h, out sat, out l);
                float lo = l, hi = 1f;
                for (int i = 0; i < 16; i++)   // kleinste Helligkeit, die das Ziel erreicht
                {
                    float mid = (lo + hi) / 2f;
                    if (Lum(FromHsl(h, sat, mid)) < 0.30f) lo = mid; else hi = mid;
                }
                return FromHsl(h, sat, hi);
            }
            if (!dark && lum > 0.25f) return Palette.Mix(c, Color.Black, 1f - 0.25f / lum);
            return c;
        }

        static void ToHsl(Color c, out float h, out float s, out float l)
        {
            float r = c.R / 255f, g = c.G / 255f, b = c.B / 255f;
            float max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
            l = (max + min) / 2f;
            if (max == min) { h = 0; s = 0; return; }
            float d = max - min;
            s = l > 0.5f ? d / (2f - max - min) : d / (max + min);
            if (max == r) h = (g - b) / d + (g < b ? 6 : 0);
            else if (max == g) h = (b - r) / d + 2;
            else h = (r - g) / d + 4;
            h *= 60f;
        }

        static Color FromHsl(float h, float s, float l)
        {
            float c = (1 - Math.Abs(2 * l - 1)) * s, x = c * (1 - Math.Abs(h / 60f % 2 - 1)), m = l - c / 2;
            float r = 0, g = 0, b = 0;
            if (h < 60) { r = c; g = x; } else if (h < 120) { r = x; g = c; } else if (h < 180) { g = c; b = x; }
            else if (h < 240) { g = x; b = c; } else if (h < 300) { r = x; b = c; } else { r = c; b = x; }
            return Color.FromArgb(Clamp((r + m) * 255), Clamp((g + m) * 255), Clamp((b + m) * 255));
        }

        static int Clamp(float v) { return Math.Max(0, Math.Min(255, (int)Math.Round(v))); }

        // Farbe je Zeile (t = 0 oben … 1 unten) nach gewähltem Effekt.
        // Glanz nur auf dunkler Taskleiste – auf heller wirkt hell auf hell blass und fransig, dort ruhiger Verlauf.
        static Color GlossAt(bool dark, float t)
        {
            Color b = Adapt(TrayIcons.IconColor, dark);
            string fx = TrayIcons.Effect;
            if (fx == TrayIcons.EffectFlat) return b;
            bool strong = fx == TrayIcons.EffectGlossStrong;
            if (!dark || fx == TrayIcons.EffectGradient)
                return dark
                    ? Palette.Mix(Palette.Mix(b, Color.White, 0.25f), Palette.Mix(b, Color.Black, 0.15f), t)
                    : Palette.Mix(Palette.Mix(b, Color.White, strong ? 0.15f : 0.10f), Palette.Mix(b, Color.Black, strong ? 0.40f : 0.30f), t);
            Color a0 = Palette.Mix(b, Color.White, strong ? 0.62f : 0.42f);   // Glanz oben
            Color a1 = Palette.Mix(b, Color.White, strong ? 0.32f : 0.20f);   // Glanz unten
            Color b1 = Palette.Mix(b, Color.Black, strong ? 0.18f : 0.12f);   // ganz unten
            if (t < 0.42f) return Palette.Mix(a0, a1, t / 0.42f);
            if (t < 0.52f) return Palette.Mix(a1, b, (t - 0.42f) / 0.10f);
            return Palette.Mix(b, b1, (t - 0.52f) / 0.48f);
        }

        static void Tint(Bitmap bmp, bool dark)
        {
            int size = bmp.Width;
            var rect = new Rectangle(0, 0, size, bmp.Height);
            var data = bmp.LockBits(rect, System.Drawing.Imaging.ImageLockMode.ReadWrite, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            var buf = new byte[data.Stride * bmp.Height];
            Marshal.Copy(data.Scan0, buf, 0, buf.Length);
            for (int y = 0; y < bmp.Height; y++)
            {
                Color c = GlossAt(dark, bmp.Height > 1 ? y / (float)(bmp.Height - 1) : 0f);
                for (int x = 0; x < size; x++)
                {
                    int o = y * data.Stride + x * 4;
                    if (buf[o + 3] == 0) continue;
                    buf[o] = c.B; buf[o + 1] = c.G; buf[o + 2] = c.R;
                }
            }
            Marshal.Copy(buf, 0, data.Scan0, buf.Length);
            bmp.UnlockBits(data);
        }

        // Roter Punkt oben rechts mit transparentem Rand (wie bei Mikrofon und Kamera)
        static void DrawLiveDot(Bitmap bmp)
        {
            int size = bmp.Width;
            float d = Math.Max(5f, size * 0.36f), ring = Math.Max(1f, size / 16f);
            if (size < 24) d = (float)Math.Round(d);
            var dot = new RectangleF(size - d, 0, d, d);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.CompositingMode = CompositingMode.SourceCopy;
                using (var cut = new SolidBrush(Color.Transparent))
                    g.FillEllipse(cut, dot.X - ring, dot.Y - ring, d + 2 * ring, d + 2 * ring);
                g.CompositingMode = CompositingMode.SourceOver;
                using (var red = new SolidBrush(Color.FromArgb(232, 17, 35))) g.FillEllipse(red, dot);
            }
        }

        // App-Symbol: "AV" als Ligatur – rechter Schenkel des A = linker Schenkel des V ("/\/") plus Querstrich im A.
        // Maße im 16er-Raster (Entwurf B, 20.12.2026), auf jede Größe skaliert, Pixelmitten bei x,5
        static Bitmap RenderAppIcon(bool dark, int size)
        {
            Color fg = dark ? Color.White : Color.FromArgb(27, 27, 27);
            var bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.Half;   // Koordinate 0,5 = Pixelmitte (wie im Entwurf)
                float k = size / 16f;
                float bottom = 13.3f * k, top = 2.7f * k;
                using (var pen = new Pen(fg, 1.9f * k) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                    g.DrawLines(pen, new[]
                    {
                        new PointF(1.8f * k, bottom), new PointF(5.75f * k, top),
                        new PointF(10.25f * k, bottom), new PointF(14.2f * k, top)
                    });
                // Querstrich im A, auf Höhe von ~65 % des Schenkels
                float cy = top + (bottom - top) * 0.65f;
                float lx = 1.8f * k + (5.75f - 1.8f) * k * (bottom - cy) / (bottom - top);
                float rx = 5.75f * k + (10.25f - 5.75f) * k * (cy - top) / (bottom - top);
                using (var pen = new Pen(fg, 1.6f * k) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawLine(pen, lx, cy, rx, cy);
            }
            return bmp;
        }


        // Glyphe per GDI zeichnen (mit Font-Hinting wie bei den Windows-Symbolen, Graustufen-Kantenglättung)
        // und als Deckkraft-Maske in Vordergrundfarbe zurückgeben. null = ging nicht (dann GDI+-Ersatz).
        static Bitmap GlyphBitmap(string glyph, string face, float em, float ox, float oy, int size, Color fg)
        {
            const uint ANTIALIASED_QUALITY = 4, DEFAULT_CHARSET = 1;
            IntPtr hfont = CreateFont(-(int)Math.Round(em), 0, 0, 0, 400, 0, 0, 0, DEFAULT_CHARSET, 0, 0, ANTIALIASED_QUALITY, 0, face);
            if (hfont == IntPtr.Zero) return null;
            try
            {
                using (var mask = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppRgb))
                {
                    using (var g = Graphics.FromImage(mask))
                    {
                        g.Clear(Color.Black);
                        IntPtr hdc = g.GetHdc();
                        try
                        {
                            IntPtr old = SelectObject(hdc, hfont);
                            SetBkMode(hdc, 1);               // TRANSPARENT
                            SetTextColor(hdc, 0xFFFFFF);     // weiß auf schwarz = Deckkraft
                            TextOut(hdc, (int)Math.Round(ox), (int)Math.Round(oy), glyph, glyph.Length);
                            SelectObject(hdc, old);
                        }
                        finally { g.ReleaseHdc(hdc); }
                    }

                    var rect = new Rectangle(0, 0, size, size);
                    var src = mask.LockBits(rect, System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                    var buf = new byte[src.Stride * size];
                    Marshal.Copy(src.Scan0, buf, 0, buf.Length);
                    mask.UnlockBits(src);

                    bool any = false;
                    // Kantenglättung je nach Helligkeit: dunkle Symbole auf heller Taskleiste leicht schlanker
                    // (wirken sonst dick). Helle Symbole unverändert – die frühere Verstärkung (0,8) glich nur
                    // die grauen Kanten durch Bitmap.GetHicon() aus, siehe CreateAlphaIcon.
                    double gamma = fg.GetBrightness() > 0.5f ? 1.0 : 1.25;
                    for (int i = 0; i < buf.Length; i += 4)
                    {
                        int c = Math.Max(buf[i], Math.Max(buf[i + 1], buf[i + 2]));
                        int a = c == 0 ? 0 : (int)Math.Round(255 * Math.Pow(c / 255.0, gamma));
                        if (a > 0) any = true;
                        buf[i] = fg.B; buf[i + 1] = fg.G; buf[i + 2] = fg.R; buf[i + 3] = (byte)a;
                    }
                    if (!any) return null;

                    var result = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                    var dst = result.LockBits(rect, System.Drawing.Imaging.ImageLockMode.WriteOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                    Marshal.Copy(buf, 0, dst.Scan0, Math.Min(buf.Length, dst.Stride * size));
                    result.UnlockBits(dst);
                    return result;
                }
            }
            catch (Exception) { return null; }
            finally { DeleteObject(hfont); }
        }

        // Filigrane Variante: Glyphen aus der Windows-Symbolschrift, direkt in Zielgröße gezeichnet
        static Bitmap RenderFont(string kind, bool on, bool live, bool dark, int size, int level)
        {
            Color fg = dark ? Color.White : Color.FromArgb(27, 27, 27);
            // Ton: wie der Windows-Lautsprecher je nach Lautstärke 0–3 Schallwellen (Volume0–Volume3), stumm = Mute
            string glyph, face;
            float topOffset = 0;
            bool slash;
            // Taskleiste: zuerst die Windows-Symbolschrift (Segoe Fluent Icons) – dieselbe, mit der Windows WLAN, Lautsprecher und
            // die Mikrofon-Anzeige zeichnet, mit Hinting auf ganze Pixel. Fluent UI System Icons haben kein Hinting und wirkten
            // bei 100 % neben den Windows-Symbolen unsauber (Andi, 23.12.2026). Sie bleiben Ersatz, z. B. ohne Segoe-Schrift.
            if (IconFont.Length == 0 && FluentIcons.Available)
            {
                // Fluent UI System Icons in der Variante für diese Pixelgröße (16/20/24/32 … – auf das Raster abgestimmt);
                // Ton: 0, 1 oder 2 Schallwellen je nach Lautstärke, stumm = durchgestrichen; Kamera aus = video_off
                string[] speaker = { "speaker_0", "speaker_1", "speaker_2", "speaker_2" };
                string name = kind == TrayIcons.Mic ? (on ? "mic" : "mic_off")
                            : kind == TrayIcons.Sound ? (on ? speaker[Math.Max(0, Math.Min(3, level))] : "speaker_mute")
                            : on ? "video" : "video_off";
                glyph = FluentIcons.Char(name, size);
                face = FluentIcons.Face;
                topOffset = FluentIcons.TopOffset(size);
                slash = false;
            }
            else
            {
                // Ersatz: Windows-Symbolschrift (Segoe Fluent Icons / MDL2)
                string[] volume = { "\uE992", "\uE993", "\uE994", "\uE995" };
                glyph = kind == TrayIcons.Mic ? (on ? "\uE720" : "\uEC54")
                      : kind == TrayIcons.Sound ? (on ? volume[Math.Max(0, Math.Min(3, level))] : "\uE74F")
                      : "\uE714";
                face = IconFont;
                slash = kind == TrayIcons.Cam && !on;
            }

            var bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                float em = size, ox = 0, oy = -topOffset;
                using (var glyphBmp = GlyphBitmap(glyph, face, em, ox, oy, size, fg))
                {
                    if (glyphBmp != null) g.DrawImageUnscaled(glyphBmp, 0, 0);
                    else if (FluentIcons.Available)
                        FluentIcons.Draw(g, kind == TrayIcons.Mic ? (on ? "mic" : "mic_off") : kind == TrayIcons.Sound ? (on ? "speaker_2" : "speaker_mute") : (on ? "video" : "video_off"),
                            new RectangleF(0, 0, size, size), fg);
                    else
                        using (var font = new Font(IconFont, em, GraphicsUnit.Pixel))
                        using (var brush = new SolidBrush(fg))
                            g.DrawString(glyph, font, brush, ox, oy, StringFormat.GenericTypographic);
                }

                // Bei kleinen Größen (100 %/125 %) ohne Kantenglättung: sonst wird die 1-px-Diagonale grau und unscharf
                bool crisp = size < 24;
                if (slash)
                {
                    // Lücke freistellen, dann dünner Schrägstrich (wie beim Mikrofon-aus-Symbol von Windows)
                    float w = Math.Max(1f, size / 16f);
                    float a = ox + em * 0.1f, b2 = ox + em * 0.9f;       // waagerecht
                    float ay = oy + em * 0.1f, by = oy + em * 0.9f;      // senkrecht
                    if (crisp) { a = (float)Math.Round(a); b2 = (float)Math.Round(b2); ay = (float)Math.Round(ay); by = (float)Math.Round(by); }
                    var mode = g.CompositingMode;
                    var smooth = g.SmoothingMode;
                    // Lücke ohne Glättung freistellen (sonst bleiben halbe Pixel stehen), Strich geglättet wie bei
                    // der Mikrofon-aus-Glyphe; Endpunkte bei kleinen Größen gerundet, damit er nicht verschwimmt
                    g.SmoothingMode = SmoothingMode.None;
                    g.CompositingMode = CompositingMode.SourceCopy;
                    using (var gap = new Pen(Color.Transparent, w * 3f)) g.DrawLine(gap, a, ay, b2, by);
                    g.CompositingMode = mode;
                    g.SmoothingMode = SmoothingMode.AntiAlias;   // ganze Koordinaten = Pixelmitten (GDI+-Standard)
                    using (var pen = new Pen(fg, w * 1.1f) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawLine(pen, a, ay, b2, by);
                    g.SmoothingMode = smooth;
                }

                if (live)
                {
                    float d = Math.Max(5f, size * 0.36f), ring = Math.Max(1f, size / 16f);
                    if (crisp) d = (float)Math.Round(d);
                    var dot = new RectangleF(size - d, 0, d, d);
                    var mode = g.CompositingMode;
                    g.CompositingMode = CompositingMode.SourceCopy;
                    using (var cut = new SolidBrush(Color.Transparent))
                        g.FillEllipse(cut, dot.X - ring, dot.Y - ring, d + 2 * ring, d + 2 * ring);
                    g.CompositingMode = mode;
                    using (var red = new SolidBrush(Color.FromArgb(232, 17, 35))) g.FillEllipse(red, dot);
                }
            }
            return bmp;
        }

        // Ersatz ohne Symbolschrift: auf 256 x 256 zeichnen und hochwertig verkleinern
        static Bitmap RenderDrawn(string kind, bool on, bool live, bool dark, int size)
        {
            const int N = 256;
            using (var hi = new Bitmap(N, N, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(hi))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.Clear(Color.Transparent);
                    Color fg = dark ? Color.White : Color.FromArgb(30, 30, 30);
                    const float scale = 1.14f;
                    g.TranslateTransform(128, 128);
                    g.ScaleTransform(scale, scale);
                    g.TranslateTransform(-128, -128);
                    DrawGlyph(g, kind, on, fg, Color.Transparent);
                    g.ResetTransform();
                    if (live) DrawLiveDot(g);
                }
                var small = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(small))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.CompositingQuality = CompositingQuality.HighQuality;
                    g.Clear(Color.Transparent);
                    g.DrawImage(hi, new Rectangle(0, 0, size, size));
                }
                return small;
            }
        }

        static Pen MakePen(Color c, float w)
        {
            return new Pen(c, w) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        }

        // Symbole im 256er-Raster; "aus" = Schrägstrich mit Lücke (Mikro, Kamera) bzw. X (Ton)
        static void DrawGlyph(Graphics g, string kind, bool on, Color fg, Color gapColor)
        {
            using (var pen = MakePen(fg, 24))
            using (var brush = new SolidBrush(fg))
            {
                if (kind == TrayIcons.App)
                {
                    // Mischpult: drei Regler
                    foreach (var r in new[] { new[] { 64f, 150f }, new[] { 128f, 90f }, new[] { 192f, 170f } })
                    {
                        g.DrawLine(pen, r[0], 40, r[0], 216);
                        g.FillEllipse(brush, r[0] - 26, r[1] - 26, 52, 52);
                    }
                    on = true;
                }
                else if (kind == TrayIcons.Mic)
                {
                    using (var p = Palette.Round(new RectangleF(94, 46, 68, 102), 34)) g.FillPath(brush, p);
                    g.DrawArc(pen, 64, 86, 128, 112, 0, 180);
                    g.DrawLine(pen, 128, 198, 128, 226);
                }
                else if (kind == TrayIcons.Cam)
                {
                    using (var p = Palette.Round(new RectangleF(34, 72, 136, 112), 22)) g.FillPath(brush, p);
                    g.FillPolygon(brush, new[] { new PointF(178, 110), new PointF(226, 80), new PointF(226, 176), new PointF(178, 146) });
                }
                else
                {
                    g.FillPolygon(brush, new[] { new PointF(36, 98), new PointF(82, 98), new PointF(138, 50), new PointF(138, 206), new PointF(82, 158), new PointF(36, 158) });
                    if (on)
                    {
                        g.DrawArc(pen, 124, 86, 60, 84, -55, 110);
                        g.DrawArc(pen, 110, 46, 112, 164, -55, 110);
                    }
                    else
                    {
                        g.DrawLine(pen, 160, 98, 216, 158);
                        g.DrawLine(pen, 216, 98, 160, 158);
                    }
                }
                if (!on && kind != TrayIcons.Sound)
                {
                    // Lücke freistellen, dann Schrägstrich
                    var mode = g.CompositingMode;
                    g.CompositingMode = CompositingMode.SourceCopy;
                    using (var gap = MakePen(gapColor, 56)) g.DrawLine(gap, 40, 220, 216, 36);
                    g.CompositingMode = mode;
                    g.DrawLine(pen, 40, 220, 216, 36);
                }
            }
        }

        // Roter Punkt oben rechts: "wird gerade benutzt"
        static void DrawLiveDot(Graphics g)
        {
            var mode = g.CompositingMode;
            g.CompositingMode = CompositingMode.SourceCopy;
            using (var ring = new SolidBrush(Color.Transparent)) g.FillEllipse(ring, 148, 0, 108, 108);
            g.CompositingMode = mode;
            using (var dot = new SolidBrush(Color.FromArgb(232, 17, 35))) g.FillEllipse(dot, 162, 14, 80, 80);
        }
    }

    // ======================= Hinweis: Symbole in die Taskleiste holen
    // Rahmenloses Fenster unten rechts (über dem Infobereich) mit kleiner Skizze der Taskleiste
    class TrayHintForm : ModernForm
    {
        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        const int W = 420, Pad = 24, ArtH = 150, StepIndent = 38;
        readonly Font titleFont, numFont, smallFont;
        readonly string[] steps;
        readonly string note;
        int titleY, stepsY, noteY;
        readonly int[] stepH = new int[2];
        int noteH;

        // fromSettings: aus den Einstellungen geöffnet – dann ohne Button "Einstellungen öffnen"
        public TrayHintForm() : this(false) { }

        public TrayHintForm(bool fromSettings)
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            Text = L.T("trayhint.title");
            titleFont = new Font("Segoe UI Semibold", 13f);
            numFont = new Font("Segoe UI Semibold", 9f);
            smallFont = new Font("Segoe UI", 9f);
            steps = new[] { L.T("trayhint.step1"), L.T("trayhint.step2") };
            note = L.T("trayhint.note");

            // Layout in logischen Einheiten (wird beim Laden skaliert)
            int textW = W - 2 * Pad - StepIndent;
            int y = Pad + ArtH + 20;
            titleY = y;
            y += Dpi.Logical(TextRenderer.MeasureText(Text, titleFont).Height) + 12;
            stepsY = y;
            for (int i = 0; i < 2; i++)
            {
                stepH[i] = Math.Max(24, Dpi.Logical(TextRenderer.MeasureText(steps[i], Font, new Size(Dpi.S(textW), 0), TextFormatFlags.WordBreak).Height));
                y += stepH[i] + 10;
            }
            y += 4;
            noteY = y;
            noteH = Dpi.Logical(TextRenderer.MeasureText(note, smallFont, new Size(Dpi.S(W - 2 * Pad), 0), TextFormatFlags.WordBreak).Height);
            y += noteH + 14;
            var never = new ModernCheckBox { Text = L.T("trayhint.never"), Location = new Point(Pad, y), Width = W - 2 * Pad };
            Controls.Add(never);
            never.CheckedChanged += (s, e) => TrayIcons.HintDisabled = never.Checked;
            y += never.Height + 18;

            var ok = new ModernButton { Text = L.T("trayhint.ok"), Primary = true, DialogResult = DialogResult.OK };
            var settings = new ModernButton { Text = L.T("trayhint.settings"), DialogResult = DialogResult.Retry };
            foreach (var b in new[] { ok, settings })
                b.Width = Math.Max(110, Dpi.Logical(TextRenderer.MeasureText(b.Text, Font).Width) + 32);
            ok.Location = new Point(W - Pad - ok.Width, y);
            settings.Location = new Point(ok.Left - 8 - settings.Width, y);
            if (!fromSettings) Controls.Add(settings);
            Controls.Add(ok);
            AcceptButton = ok;
            CancelButton = ok;
            ClientSize = new Size(W, y + 32 + Pad);
            Shown += (s, e) => ok.Focus();
            MouseDown += (s, e) =>
            {
                if (e.Button != MouseButtons.Left) return;
                ReleaseCapture();
                SendMessage(Handle, 0xA1 /* WM_NCLBUTTONDOWN */, (IntPtr)2 /* HTCAPTION */, IntPtr.Zero);
            };
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.RoundCorners(Handle);
        }

        // Fenster rechts unten über dem Infobereich, dort wo die Symbole hin sollen
        public override void PositionWindow()
        {
            var wa = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(wa.Right - Width - Dpi.S(16), wa.Bottom - Height - Dpi.S(16));
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { titleFont.Dispose(); numFont.Dispose(); smallFont.Dispose(); }
            base.Dispose(disposing);
        }

        static Rectangle R(int x, int y, int w, int h) { return new Rectangle(Dpi.S(x), Dpi.S(y), Dpi.S(w), Dpi.S(h)); }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            // Ohne Windows 11 gibt es keinen Systemrahmen: selbst einen zeichnen
            if (!Theme.IsWin11)
                using (var pen = new Pen(Palette.Border)) g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);

            DrawArt(g, R(Pad, Pad, W - 2 * Pad, ArtH));

            TextRenderer.DrawText(g, Text, titleFont, new Point(Dpi.S(Pad), Dpi.S(titleY)), Palette.Fore, TextFormatFlags.NoPrefix);

            int y = stepsY;
            int textW = W - 2 * Pad - StepIndent;
            for (int i = 0; i < 2; i++)
            {
                var circle = R(Pad, y, 24, 24);
                using (var b = new SolidBrush(Palette.Accent)) g.FillEllipse(b, circle);
                TextRenderer.DrawText(g, (i + 1).ToString(), numFont, circle, Palette.OnAccent,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                var tr = R(Pad + StepIndent, y + (stepH[i] <= 24 ? 2 : 0), textW, stepH[i] + 4);
                TextRenderer.DrawText(g, steps[i], Font, tr, Palette.Fore, TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
                y += stepH[i] + 10;
            }

            TextRenderer.DrawText(g, note, smallFont, R(Pad, noteY, W - 2 * Pad, noteH + 4), Palette.ForeDim,
                TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        }

        // Skizze: Überlauf-Fenster über dem ^, Pfeil zu den drei Symbolen in der Taskleiste
        void DrawArt(Graphics g, Rectangle area)
        {
            bool dark = Palette.Dark;
            Func<int, int, int, Color> C = (r, gg, b) => Color.FromArgb(r, gg, b);
            Color bg = dark ? C(39, 39, 39) : C(233, 236, 241);
            Color bar = dark ? C(28, 28, 28) : C(248, 248, 248);
            Color line = dark ? C(60, 60, 60) : C(214, 217, 222);
            Color fg = dark ? C(235, 235, 235) : C(40, 40, 40);
            Color dim = dark ? C(130, 130, 130) : C(150, 150, 150);
            float k = Dpi.F;

            using (var path = Palette.Round(area, 10 * k))
            {
                using (var b = new SolidBrush(bg)) g.FillPath(b, path);
                var clip = g.Clip;
                g.SetClip(path);

                // Taskleiste unten
                int barH = (int)(44 * k);
                var barRect = new Rectangle(area.X, area.Bottom - barH, area.Width, barH);
                using (var b = new SolidBrush(bar)) g.FillRectangle(b, barRect);
                using (var pen = new Pen(line)) g.DrawLine(pen, barRect.X, barRect.Y, barRect.Right, barRect.Y);
                float cy = barRect.Y + barH / 2f;

                // rechts: Uhr, davor System-Symbole (angedeutet)
                using (var f = new Font("Segoe UI", 8.5f))
                {
                    var clock = new Rectangle(barRect.Right - (int)(62 * k), barRect.Y, (int)(54 * k), barH);
                    TextRenderer.DrawText(g, "11:28\n19.12.", f, clock, fg, TextFormatFlags.VerticalCenter | TextFormatFlags.Right | TextFormatFlags.NoPadding);
                }
                float sysX = barRect.Right - 70 * k;
                using (var b = new SolidBrush(Color.FromArgb(dark ? 90 : 70, fg)))
                    for (int i = 0; i < 3; i++)
                        g.FillEllipse(b, sysX - (i + 1) * 20 * k, cy - 4 * k, 8 * k, 8 * k);

                // Zielplatz: drei Symbole, hervorgehoben
                int icon = (int)(20 * k), gap = (int)(10 * k);
                // Reihenfolge wie überall: Kamera, Ton, Mikrofon (Kamera nur bei Kamerasteuerung)
                string[] kinds = Settings.CameraControl
                    ? new[] { TrayIcons.App, TrayIcons.Cam, TrayIcons.Sound, TrayIcons.Mic }
                    : new[] { TrayIcons.App, TrayIcons.Sound, TrayIcons.Mic };
                bool[] states = Settings.CameraControl ? new[] { true, true, false, true } : new[] { true, false, true };
                int n = kinds.Length;
                int slotW = n * icon + (n - 1) * gap + (int)(16 * k);
                var slot = new RectangleF(sysX - 3 * 20 * k - 14 * k - slotW, cy - 16 * k, slotW, 32 * k);
                using (var p = Palette.Round(slot, 6 * k))
                {
                    using (var b = new SolidBrush(Color.FromArgb(dark ? 50 : 35, Palette.Accent))) g.FillPath(b, p);
                    using (var pen = new Pen(Palette.Accent, 1.5f * k) { DashStyle = DashStyle.Dash }) g.DrawPath(pen, p);
                }
                for (int i = 0; i < n; i++)
                {
                    float ix = slot.X + 8 * k + i * (icon + gap);
                    using (var bmp = IconRenderer.Render(kinds[i], states[i], false, dark, icon))
                        g.DrawImage(bmp, ix, cy - icon / 2f, icon, icon);
                }

                // ^ links davon
                float chevX = slot.X - 26 * k;
                var chevBox = new RectangleF(chevX - 12 * k, cy - 14 * k, 24 * k, 28 * k);
                using (var p = Palette.Round(chevBox, 5 * k))
                using (var b = new SolidBrush(Color.FromArgb(dark ? 40 : 22, fg))) g.FillPath(b, p);
                using (var pen = new Pen(fg, 1.6f * k) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                    g.DrawLines(pen, new[] { new PointF(chevX - 5 * k, cy + 2.5f * k), new PointF(chevX, cy - 2.5f * k), new PointF(chevX + 5 * k, cy + 2.5f * k) });

                // Überlauf-Fenster über dem ^ mit „blassen" Symbolen
                var pop = new RectangleF(chevX - 62 * k, area.Y + 14 * k, 124 * k, 50 * k);
                using (var p = Palette.Round(pop, 8 * k))
                {
                    using (var b = new SolidBrush(bar)) g.FillPath(b, p);
                    using (var pen = new Pen(line)) g.DrawPath(pen, p);
                }
                var ia = new System.Drawing.Imaging.ImageAttributes();
                ia.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix { Matrix33 = 0.45f });
                for (int i = 0; i < n; i++)
                {
                    float ix = pop.X + 15 * k + i * (icon + 4 * k);
                    using (var bmp = IconRenderer.Render(kinds[i], states[i], false, dark, icon))
                        g.DrawImage(bmp, new Rectangle((int)ix, (int)(pop.Y + pop.Height / 2 - icon / 2f), icon, icon), 0, 0, icon, icon, GraphicsUnit.Pixel, ia);
                }
                ia.Dispose();
                // kleine Verbindung Popup → ^
                using (var pen = new Pen(line, 1f * k) { DashStyle = DashStyle.Dot })
                    g.DrawLine(pen, chevX, pop.Bottom + 3 * k, chevX, chevBox.Y - 3 * k);

                // geschwungener Pfeil vom Überlauf zum Zielplatz
                var start = new PointF(pop.Right + 6 * k, pop.Y + pop.Height / 2);
                var end = new PointF(slot.X + slot.Width / 2, slot.Y - 6 * k);
                using (var pen = new Pen(Palette.Accent, 2.2f * k) { StartCap = LineCap.Round })
                {
                    pen.CustomEndCap = new AdjustableArrowCap(4.5f, 4.5f, true);
                    g.DrawBezier(pen, start, new PointF(end.X - 10 * k, start.Y - 6 * k), new PointF(end.X, start.Y + 4 * k), end);
                }

                g.Clip = clip;
            }
            using (var path = Palette.Round(area, 10 * k))
            using (var pen = new Pen(Palette.Border)) g.DrawPath(pen, path);
        }
    }

    // ======================= Über AV Tray Controller
    class AboutForm : ModernForm
    {
        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        const int W = 400, Pad = 24, IconSize = 64;
        public const string ProjectUrl = "https://github.com/xandi2072/av-tray-controller";
        readonly Font titleFont, smallFont;
        readonly Bitmap logo;
        readonly string version, desc, copyright, license;
        int descY, descH, copyY;

        public AboutForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            Text = L.T("about.title");
            titleFont = new Font("Segoe UI Semibold", 14f);
            smallFont = new Font("Segoe UI", 9f);
            logo = LoadLogo(Dpi.S(IconSize));
            var v = Assembly.GetExecutingAssembly().GetName().Version;
            version = L.T("about.version", v.Major + "." + v.Minor + "." + v.Build);
            desc = L.T("about.desc");
            copyright = "© 2026 Andreas Stegmann";
            license = L.T("about.license");

            int textW = W - 2 * Pad;
            descY = Pad + IconSize + 18;
            descH = Dpi.Logical(TextRenderer.MeasureText(desc, Font, new Size(Dpi.S(textW), 0), TextFormatFlags.WordBreak).Height);
            copyY = descY + descH + 14;
            // Projektseite (neue Versionen, Quellcode, Fehler melden) – dritte Zeile unter Copyright und Lizenz
            var link = new LinkText { Text = ProjectUrl.Replace("https://", ""), Url = ProjectUrl, Font = smallFont, Location = new Point(Pad, copyY + 40) };
            link.Size = new Size(Dpi.Logical(TextRenderer.MeasureText(link.Text, smallFont).Width) + 4, 20);
            Controls.Add(link);
            int y = copyY + 3 * 20 + 22;

            var ok = new ModernButton { Text = L.T("common.ok"), Primary = true, DialogResult = DialogResult.OK };
            var lic = new ModernButton { Text = L.T("about.showLicense") };
            foreach (var b in new[] { ok, lic })
                b.Width = Math.Max(98, Dpi.Logical(TextRenderer.MeasureText(b.Text, Font).Width) + 32);
            ok.Location = new Point(W - Pad - ok.Width, y);
            lic.Location = new Point(Pad, y);
            lic.Click += (s, e) => Dialogs.Info(this, L.T("about.licenseTitle"), LicenseText());
            ok.Click += (s, e) => Close();   // auch ohne ShowDialog schließen
            KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) Close(); };
            Controls.Add(lic);
            Controls.Add(ok);
            AcceptButton = ok;
            CancelButton = ok;
            ClientSize = new Size(W, y + 32 + Pad);
            Shown += (s, e) => ok.Focus();
            MouseDown += (s, e) =>
            {
                if (e.Button != MouseButtons.Left) return;
                ReleaseCapture();
                SendMessage(Handle, 0xA1 /* WM_NCLBUTTONDOWN */, (IntPtr)2 /* HTCAPTION */, IntPtr.Zero);
            };
        }

        // Programmsymbol in passender Größe (aus der eingebauten app.ico, sonst aus der EXE).
        // Die ICO enthält PNG-Bilder: das kleinste, das mindestens so groß ist, wird hochwertig verkleinert
        // (vorher: nächstliegende Größe mit einfacher Skalierung – sichtbar unscharf).
        public static Bitmap LoadLogo(int size)
        {
            try
            {
                using (var st = Assembly.GetExecutingAssembly().GetManifestResourceStream("app.ico"))
                    if (st != null)
                    {
                        var data = new byte[st.Length];
                        st.Read(data, 0, data.Length);
                        int count = BitConverter.ToUInt16(data, 4), best = -1, bestSize = int.MaxValue, largest = -1, largestSize = 0;
                        for (int i = 0; i < count; i++)
                        {
                            int e = 6 + 16 * i, w = data[e] == 0 ? 256 : data[e];
                            if (w >= size && w < bestSize) { best = i; bestSize = w; }
                            if (w > largestSize) { largest = i; largestSize = w; }
                        }
                        if (best < 0) best = largest;
                        int entry = 6 + 16 * best;
                        int len = BitConverter.ToInt32(data, entry + 8), off = BitConverter.ToInt32(data, entry + 12);
                        using (var ms = new MemoryStream(data, off, len))
                        using (var src = Image.FromStream(ms))
                        {
                            var bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                            using (var g = Graphics.FromImage(bmp))
                            {
                                g.Clear(Color.Transparent);
                                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                                g.CompositingQuality = CompositingQuality.HighQuality;
                                g.DrawImage(src, new Rectangle(0, 0, size, size));
                            }
                            return bmp;
                        }
                    }
            }
            catch (Exception) { }
            try
            {
                using (var ico = Icon.ExtractAssociatedIcon(Application.ExecutablePath)) return new Bitmap(ico.ToBitmap(), size, size);
            }
            catch (Exception) { return null; }
        }

        static string LicenseText()
        {
            string own = ResourceText("LICENSE"), third = ResourceText("THIRD-PARTY-NOTICES.txt");
            return third == null ? own : own + "\n\n" + third;
        }

        // eingebetteter Text, Absätze zu je einer Zeile zusammengefasst (sauberer Umbruch im Dialog)
        static string ResourceText(string name)
        {
            try
            {
                using (var st = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
                    if (st != null)
                        using (var r = new StreamReader(st, Encoding.UTF8))
                        {
                            // Zeilenumbrüche innerhalb von Absätzen entfernen, damit der Text sauber umbricht
                            string t = r.ReadToEnd().Replace("\r\n", "\n");
                            var parts = t.Split(new[] { "\n\n" }, StringSplitOptions.RemoveEmptyEntries);
                            for (int i = 0; i < parts.Length; i++) parts[i] = parts[i].Replace("\n", " ").Trim();
                            return string.Join("\n\n", parts);
                        }
            }
            catch (Exception) { }
            return name == "LICENSE" ? "MIT License – Copyright (c) 2026 Andreas Stegmann" : null;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.RoundCorners(Handle);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { titleFont.Dispose(); smallFont.Dispose(); if (logo != null) logo.Dispose(); }
            base.Dispose(disposing);
        }

        static Rectangle R(int x, int y, int w, int h) { return new Rectangle(Dpi.S(x), Dpi.S(y), Dpi.S(w), Dpi.S(h)); }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            if (!Theme.IsWin11)
                using (var pen = new Pen(Palette.Border)) g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);

            if (logo != null) g.DrawImage(logo, Dpi.S(Pad), Dpi.S(Pad), Dpi.S(IconSize), Dpi.S(IconSize));
            int tx = Pad + IconSize + 16;
            TextRenderer.DrawText(g, "AV Tray Controller", titleFont, R(tx, Pad + 6, W - tx - Pad, 30), Palette.Fore,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(g, version, Font, R(tx, Pad + 38, W - tx - Pad, 22), Palette.ForeDim,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

            TextRenderer.DrawText(g, desc, Font, R(Pad, descY, W - 2 * Pad, descH + 4), Palette.Fore,
                TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);

            using (var pen = new Pen(Palette.Border)) g.DrawLine(pen, Dpi.S(Pad), Dpi.S(copyY - 7), Dpi.S(W - Pad), Dpi.S(copyY - 7));
            TextRenderer.DrawText(g, copyright, smallFont, R(Pad, copyY, W - 2 * Pad, 20), Palette.ForeDim,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, license, smallFont, R(Pad, copyY + 20, W - 2 * Pad, 20), Palette.ForeDim,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }

    // ======================= Tray-Anwendung =======================

    // Eine Zeile der ausführlichen Statusmeldung: kleines farbiges Symbol + Text ("Bezeichnung: Wert" wird zweifarbig)
    class OverlayLine
    {
        public string Text;
        public Glyph Icon = Glyph.None;   // None = ohne Symbol (z. B. "…")
        public Color Color = Color.Gray;
        public bool Active = true;
        public bool Dim;                  // z. B. "übersprungen": gedämpft
        public int Indent;                // Schritte eines verschachtelten Sets
    }

    class Note
    {
        public string Text;
        public Color Color;
        public bool Warn;
        public Glyph Icon;
        public bool Active = true;
        public List<OverlayLine> Details;   // ausführliche Anzeige: einzelne Schritte (z. B. eines Sets)
        public string Sub;                  // kurze Anzeige: gedämpfte zweite Zeile (z. B. was beim Set fehlt)
        public int Missing;                 // Anzahl nicht angeschlossener Geräte (für "2 Geräte des Sets nicht angeschlossen")
        // Text mit Zusatz in einer Zeile (für zusammengefasste Meldungen und verschachtelte Sets)
        public string FullText { get { return Sub == null ? Text : Text + " – " + Sub; } }
        public Note(string text, Color color, bool warn) : this(text, color, warn, warn ? Glyph.Warning : Glyph.Check, true) { }
        public Note(string text, Color color, bool warn, Glyph icon, bool active)
        {
            Text = text; Color = color; Warn = warn; Icon = warn ? Glyph.Warning : icon; Active = active;
        }
    }

    class TrayApp : ApplicationContext
    {
        const string AppName = "AV Tray Controller";
        const string RunValue = "AVTrayController";
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public static readonly Color Red = Color.FromArgb(207, 34, 46);
        public static readonly Color Green = Color.FromArgb(46, 160, 67);
        public static readonly Color Blue = Color.FromArgb(56, 132, 255);
        public static readonly Color Orange = Color.FromArgb(230, 140, 20);
        // "wird gerade benutzt": eigenes Rot (unsichtbar anders), damit es bei "Wie die Tray-Symbole" rot bleibt
        public static readonly Color LiveRed = Color.FromArgb(208, 34, 46);
        // "aus" bei "Wie die Tray-Symbole" – bewusst nicht Color.Gray (das bedeutet "gedämpft": kein Gerät/übersprungen)
        public static readonly Color OffGray = Color.FromArgb(118, 118, 118);

        readonly Dictionary<string, NotifyIcon> icons = new Dictionary<string, NotifyIcon>();   // Reihenfolge: Mikro, Ton, Kamera
        bool liveMic, liveCam;          // roter Punkt (Live-Warnung an und gerade in Benutzung)
        bool rawMic, rawCam, liveChecked;   // gerade in Benutzung (unabhängig von der Anzeige)
        DateTime lastLiveCheck = DateTime.MinValue;
        readonly System.Windows.Forms.Timer timer;
        HotkeyWindow hotkey;
        readonly Overlay overlay = new Overlay();
        readonly ToolStripMenuItem allItem, micItem, soundItem, camItem, setsMenu, camMenu, settingsItem, quitItem;
        readonly ToolStripSeparator deviceSeparator = new ToolStripSeparator();
        readonly List<ToolStripItem> deviceItems = new List<ToolStripItem>();   // Geräte direkt im Menü, bei jedem Öffnen neu
        ContextMenuStrip trayMenu;
        QuickPanel quickPanel;
        SettingsForm settingsForm;
        bool wantMuted, wantSoundMuted, adminTask;

        public TrayApp()
        {

            Palette.Refresh();
            ToolStripManager.Renderer = new ModernRenderer();
            var menu = new ContextMenuStrip();
            allItem = MakeSwitch(Commands.AllToggle);
            allItem.Font = new Font(Theme.MenuFont, FontStyle.Bold);
            micItem = MakeSwitch(Commands.MicToggle);
            soundItem = MakeSwitch(Commands.SoundToggle);
            camItem = MakeSwitch(Commands.CamToggle);
            setsMenu = MakeSubmenu(FillSetMenu);
            camMenu = MakeSubmenu(FillCameraMenu);
            settingsItem = new ToolStripMenuItem("", null, (s, e) => ShowSettings());
            quitItem = new ToolStripMenuItem("", null, (s, e) => Quit());
            // Autostart, Admin-Start, Sets bearbeiten und "Über" stehen in den Einstellungen bzw. im Sets-Untermenü
            menu.Items.AddRange(new ToolStripItem[]
            {
                allItem, new ToolStripSeparator(),
                camItem, soundItem, micItem, deviceSeparator,
                // Geräte in der Reihenfolge Kamera, Wiedergabe, Mikrofon: nach "Kamera" werden beim Öffnen
                // Wiedergabegeräte und Mikrofone eingefügt (als Liste oder Untermenü, siehe Einstellung)
                camMenu,
                setsMenu, new ToolStripSeparator(),
                settingsItem, quitItem
            });
            Theme.StyleDropDown(menu);
            UpdateMenuTexts();
            trayMenu = menu;
            // WinForms öffnet das Menü an der Maus und hält es nur im Bildschirm – es ragte dann in die Taskleiste.
            // Wie das Panel: mit 12 px Abstand innerhalb des Arbeitsbereichs (über/neben der Taskleiste, weg vom Rand) (Andi)
            menu.Opened += (s, e) =>
            {
                var area = Screen.FromPoint(Cursor.Position).WorkingArea;
                int m = Dpi.S(12);
                int x = Math.Max(area.Left + m, Math.Min(menu.Left, area.Right - menu.Width - m));
                int y = Math.Max(area.Top + m, Math.Min(menu.Top, area.Bottom - menu.Height - m));
                if (x != menu.Left || y != menu.Top) menu.Location = new Point(x, y);
            };
            // Klick auf einen Schalter: Menü bleibt offen, erst ein Klick woanders schließt es
            bool keepOpen = false;
            menu.ItemClicked += (s, e) => keepOpen = ModernRenderer.SwitchTag.Equals(e.ClickedItem.Tag);
            menu.Closing += (s, e) =>
            {
                if (keepOpen && e.CloseReason == ToolStripDropDownCloseReason.ItemClicked) e.Cancel = true;
                keepOpen = false;
            };
            menu.Opening += (s, e) => PrepareMenu();

            int total, muted;
            Audio.GetMicMuteState(out total, out muted);
            wantMuted = total > 0 && muted == total;
            int rTotal, rMuted;
            Audio.GetMuteState(EDataFlow.eRender, out rTotal, out rMuted);
            wantSoundMuted = rTotal > 0 && rMuted == rTotal;
            EnsureIcons(false);

            // Beim ersten Start erklären, wie man die Symbole in die Taskleiste holt
            if (!TrayIcons.HintShown)
            {
                var hintTimer = new System.Windows.Forms.Timer { Interval = 1500 };
                hintTimer.Tick += (s, e) => { hintTimer.Stop(); hintTimer.Dispose(); ShowTrayHint(); };
                hintTimer.Start();
            }

            ApplyHotkey(true);

            adminTask = AdminAutostart.Exists();
            // Admin-Start übernimmt den Autostart; ein zusätzlicher normaler Eintrag (z. B. vom Installer gesetzt)
            // würde das Programm beim Anmelden doppelt starten
            if (adminTask && Autostart.Enabled) Autostart.Enabled = false;
            else Autostart.AddMissingArg();

            timer = new System.Windows.Forms.Timer { Interval = 1000 };
            timer.Tick += (s, e) => Refresh();
            timer.Start();

            // Beim Anmelden (v. a. Admin-Start über die Aufgabenplanung) ist der Infobereich oft noch nicht bereit:
            // Windows verwirft die Symbole dann still, die App lief ohne sichtbares Symbol weiter (Andi 29.12.2026).
            // Daher in der ersten Zeit nachsehen und fehlende Symbole neu anmelden.
            if (Program.StartedAtLogon)
            {
                int checks = 0;
                var iconCheck = new System.Windows.Forms.Timer { Interval = 5000 };
                iconCheck.Tick += (s, e) =>
                {
                    if (++checks >= 36) { iconCheck.Stop(); iconCheck.Dispose(); }   // 3 Minuten lang alle 5 s
                    foreach (var ni in icons.Values)
                        if (!TrayPresence.IsShown(ni)) { ni.Visible = false; ni.Visible = true; }
                };
                iconCheck.Start();
            }
        }

        static string Esc(string text) { return text.Replace("&", "&&"); }

        // ---------- Tray-Symbole ----------

        NotifyIcon FirstIcon()
        {
            foreach (var kind in TrayIcons.All) if (icons.ContainsKey(kind)) return icons[kind];
            return null;
        }

        // Symbole gemäß Einstellungen anlegen oder entfernen (immer in der Reihenfolge Mikro, Ton, Kamera)
        void EnsureIcons(bool hintIfAdded)
        {
            var wanted = TrayIcons.Enabled;
            bool added = false;
            foreach (var kind in TrayIcons.All)
            {
                NotifyIcon ni;
                bool has = icons.TryGetValue(kind, out ni);
                if (wanted.Contains(kind) && !has) { icons[kind] = CreateIcon(kind); added = true; }
                else if (!wanted.Contains(kind) && has)
                {
                    ni.Visible = false;
                    ni.Dispose();
                    icons.Remove(kind);
                }
            }
            ApplyTrayStyle();
            lastLiveCheck = DateTime.MinValue;
            Refresh();
            if (added && hintIfAdded) ShowTrayHint();
        }

        NotifyIcon CreateIcon(string kind)
        {
            var ni = new NotifyIcon { Text = AppName, Icon = IconRenderer.Get(kind, false, false), Visible = true };
            ni.MouseClick += (s, e) =>
            {
                if (e.Button != MouseButtons.Left) return;
                RunTop(Bindings.Get(TrayIcons.LeftClickTrigger(kind)));
            };
            ni.MouseUp += (s, e) => { if (e.Button == MouseButtons.Right && TrayStyle.Current == TrayStyle.Panel) ShowQuickPanel(); };
            // Kompaktes Menü schon beim Drücken füllen: Die Position wird vor "Opening" aus der bisherigen Größe berechnet –
            // ändert sich die Größe erst dort (z. B. Geräteauswahl umgestellt), stand das Menü mitten im Bildschirm
            ni.MouseDown += (s, e) => { if (e.Button == MouseButtons.Right && TrayStyle.Current == TrayStyle.Menu) PrepareMenu(); };
            return ni;
        }

        void ShowTrayHint()
        {
            TrayIcons.HintShown = true;
            if (TrayIcons.HintDisabled) return;
            bool openSettings;
            using (var f = new TrayHintForm()) openSettings = f.ShowDialog() == DialogResult.Retry;
            if (openSettings) { ShowSettings(); settingsForm.ShowPage(1); }
        }

        // Symbole und Tooltips aktualisieren
        void UpdateIcons(int micTotal, int micMuted, int sndTotal, int sndMuted)
        {
            if ((DateTime.Now - lastLiveCheck).TotalSeconds >= 2)
            {
                Palette.Refresh();   // Akzentfarbe/Hell-Dunkel geändert? Symbole im Stil "In Akzentfarbe" ziehen mit
                bool warn = TrayIcons.LiveWarning, messages = TrayIcons.LiveMessages;
                bool check = warn || messages;
                bool micNow = check && LiveUse.InUse("microphone");
                bool camNow = check && LiveUse.InUse("webcam");
                // Statusmeldung nur beim Beginn der Nutzung (nicht beim Programmstart, falls schon etwas läuft)
                if (messages && liveChecked)
                {
                    var notes = new List<Note>();
                    if (camNow && !rawCam) notes.Add(new Note(L.T("note.camInUse"), LiveRed, false, Glyph.Camera, true));
                    if (micNow && !rawMic) notes.Add(new Note(L.T("note.micInUse"), LiveRed, false, Glyph.Mic, true));
                    if (notes.Count > 0) ShowSummary(notes);
                }
                if (micNow != rawMic || camNow != rawCam) appTipTime = DateTime.MinValue;   // Tooltip sofort neu
                rawMic = micNow;
                rawCam = camNow;
                liveChecked = true;
                liveMic = warn && micNow;   // roter Punkt nur bei eingeschalteter Live-Warnung
                liveCam = warn && camNow;
                LiveUse.Mic = liveMic;
                LiveUse.Cam = liveCam;
                lastLiveCheck = DateTime.Now;
            }
            bool micOn = micMuted < micTotal, sndOn = sndMuted < sndTotal;
            int camCount = Settings.CameraControl ? Cameras.Cached().Count : 0;   // ohne Kamerasteuerung: keine Kamera-Anzeige
            bool camOn = Camera.IsOn && camCount > 0;
            foreach (var kv in icons)
            {
                bool on, live = false;
                string tip;
                if (kv.Key == TrayIcons.App)
                {
                    // Roter Punkt am App-Symbol nur, wenn Mikrofon bzw. Kamera kein eigenes Symbol haben
                    // (ausgeblendet oder Kamerasteuerung aus) – sonst sitzt er dort
                    bool appLive = (liveMic && !icons.ContainsKey(TrayIcons.Mic)) || (liveCam && !icons.ContainsKey(TrayIcons.Cam));
                    var icon0 = IconRenderer.Get(kv.Key, true, appLive);
                    if (kv.Value.Icon != icon0) kv.Value.Icon = icon0;
                    SetTip(kv.Value, AppTooltip(micTotal, micMuted, sndTotal, sndMuted, camOn, camCount));
                    continue;
                }
                if (kv.Key == TrayIcons.Mic)
                {
                    on = micOn; live = liveMic;
                    tip = micTotal == 0 ? L.T("tip.mic.none") : L.T(on ? "tip.mic.on" : "tip.mic.off");
                }
                else if (kv.Key == TrayIcons.Sound)
                {
                    on = sndOn;
                    tip = sndTotal == 0 ? L.T("tip.sound.none") : L.T(on ? "tip.sound.on" : "tip.sound.off");
                }
                else
                {
                    on = camOn; live = liveCam;
                    tip = camCount == 0 ? L.T("tip.cam.none") : L.T(on ? "tip.cam.on" : "tip.cam.off");
                }
                if (live) tip += " – " + L.T("tip.live");
                var icon = IconRenderer.Get(kv.Key, on, live, kv.Key == TrayIcons.Sound ? VolumeLevel() : 3);
                if (kv.Value.Icon != icon) kv.Value.Icon = icon;
                string text = "AV Tray · " + tip;
                text = text.Length > 63 ? text.Substring(0, 63) : text;
                if (kv.Value.Text != text) kv.Value.Text = text;
            }
        }

        // Lautstärke des Wiedergabegeräts als Stufe 0–3 (wie die Schallwellen am Windows-Lautsprecher)
        static int VolumeLevel()
        {
            try
            {
                string id = Audio.GetDefaultId(EDataFlow.eRender);
                if (id == null) return 3;
                int v = Audio.GetVolumePercent(id);
                return v == 0 ? 0 : v <= 33 ? 1 : v <= 66 ? 2 : 3;
            }
            catch (Exception) { return 3; }
        }

        // ---------- Tooltip am App-Symbol ----------
        // AV Tray Controller / Set: … (nur solange der Zustand noch zum Set passt) / Mikro / Ton / Kamera

        string appTip = AppName;
        DateTime appTipTime = DateTime.MinValue;

        string AppTooltip(int micTotal, int micMuted, int sndTotal, int sndMuted, bool camOn, int camCount)
        {
            // Geräteliste per COM abfragen kostet etwas – höchstens alle 2 s (nach Befehlen sofort, siehe RunTop)
            if ((DateTime.Now - appTipTime).TotalMilliseconds < 2000) return appTip;
            appTipTime = DateTime.Now;
            try
            {
                var lines = new List<string> { AppName };
                var inUse = new List<string>();
                if (rawCam) inUse.Add(L.T("qp.camera"));
                if (rawMic) inUse.Add(L.T("qp.mic"));
                if (inUse.Count > 0) lines.Add(L.T("tip.app.inUse", string.Join(", ", inUse.ToArray())));
                string set = MatchingSet(micTotal, micMuted, sndTotal, sndMuted, camOn);
                if (set != null) lines.Add(L.T("tip.app.set", set));

                if (camCount > 0)
                {
                    var active = Cameras.ActiveSingle(Cameras.Cached());
                    string state = L.T(camOn ? "tip.app.on" : "tip.app.off");
                    lines.Add(L.T("tip.app.cam", camOn && active != null ? ShortName(active.Name) + " · " + state : state));
                }

                var spk = Audio.List(EDataFlow.eRender).Find(d => d.IsDefault);
                lines.Add(L.T("tip.app.sound", spk == null ? L.T("tip.app.none")
                    : ShortName(spk.Name) + " · " + (sndMuted < sndTotal ? Audio.GetVolumePercent(spk.Id) + " %" : L.T("tip.app.muted"))));

                var mic = Audio.List(EDataFlow.eCapture).Find(d => d.IsDefault);
                lines.Add(L.T("tip.app.mic", mic == null ? L.T("tip.app.none")
                    : ShortName(mic.Name) + " · " + L.T(micMuted < micTotal ? "tip.app.on" : "tip.app.muted")));

                appTip = string.Join("\n", lines.ToArray());
            }
            catch (Exception) { appTip = AppName; }
            return appTip;
        }

        // "Beyer MMX 330 (Realtek(R) Audio)" → "Beyer MMX 330"; bei einem einzelnen Wort wie
        // "Lautsprecher (Stream To Speaker)" bleibt der Zusatz, sonst wäre der Name nichtssagend
        static string ShortName(string name)
        {
            name = DeviceNames.Strip(name);
            return name.Length > 32 ? name.Substring(0, 31) + "…" : name;
        }

        // Tooltip setzen; .NET erlaubt nur 63 Zeichen, Windows 127 – daher am internen Feld vorbei
        static void SetTip(NotifyIcon ni, string text)
        {
            if (ni.Text == text) return;
            if (text.Length <= 63) { ni.Text = text; return; }
            if (text.Length > 127) text = text.Substring(0, 127);
            try
            {
                var t = typeof(NotifyIcon);
                const BindingFlags hidden = BindingFlags.NonPublic | BindingFlags.Instance;
                t.GetField("text", hidden).SetValue(ni, text);
                if ((bool)t.GetField("added", hidden).GetValue(ni))
                    t.GetMethod("UpdateIcon", hidden).Invoke(ni, new object[] { true });
            }
            catch (Exception) { ni.Text = text.Substring(0, 63); }
        }

        // Erwarteter Zustand nach einem Set (null = Set legt das nicht fest oder Ergebnis unklar, z. B. bei "umschalten")
        class SetState
        {
            public string Playback, Mic, Cam;
            public bool? MicMuted, SoundMuted, CamOn;
            public bool Any { get { return Playback != null || Mic != null || Cam != null || MicMuted.HasValue || SoundMuted.HasValue || CamOn.HasValue; } }
        }

        static bool? Invert(bool? v) { return v.HasValue ? !v.Value : (bool?)null; }

        static void Collect(List<Command> cmds, SetState st, int depth)
        {
            foreach (var c in cmds)
            {
                switch (c.Type)
                {
                    case Commands.MicMute: st.MicMuted = true; break;
                    case Commands.MicUnmute: st.MicMuted = false; break;
                    case Commands.MicToggle: st.MicMuted = Invert(st.MicMuted); break;
                    case Commands.MicNext: st.Mic = null; break;
                    case Commands.MicUse: st.Mic = c.Arg; break;
                    case Commands.SoundMute: st.SoundMuted = true; break;
                    case Commands.SoundUnmute: st.SoundMuted = false; break;
                    case Commands.SoundToggle: st.SoundMuted = Invert(st.SoundMuted); break;
                    case Commands.PlaybackNext: st.Playback = null; break;
                    case Commands.PlaybackUse: st.Playback = c.Arg; break;
                    case Commands.CamOff: st.CamOn = false; break;
                    case Commands.CamOn: st.CamOn = true; break;
                    case Commands.CamToggle: st.CamOn = Invert(st.CamOn); break;
                    case Commands.CamNext: st.Cam = null; break;
                    case Commands.CamUse: st.Cam = c.Arg; st.CamOn = true; break;
                    case Commands.CamEnableDevices: st.Cam = null; st.CamOn = null; break;
                    case Commands.PrivacyToggle: st.MicMuted = Invert(st.MicMuted); st.CamOn = Invert(st.CamOn); break;
                    case Commands.AllToggle:
                        st.MicMuted = Invert(st.MicMuted); st.SoundMuted = Invert(st.SoundMuted); st.CamOn = Invert(st.CamOn); break;
                    case Commands.AllOff: st.MicMuted = true; st.SoundMuted = true; st.CamOn = false; break;
                    case Commands.AllOn: st.MicMuted = false; st.SoundMuted = false; st.CamOn = true; break;
                    case Commands.SetRun:
                        var sub = depth < 3 ? Profiles.Find(c.Arg) : null;
                        if (sub != null) Collect(sub.Commands, st, depth + 1);
                        break;
                    case Commands.SetNext:
                        st.Playback = st.Mic = st.Cam = null; st.MicMuted = st.SoundMuted = st.CamOn = null; break;
                    // Lautstärke bewusst nicht: wer nachregelt, hat das Set trotzdem noch aktiv
                }
            }
        }

        // Name des zuletzt ausgeführten Sets, wenn der aktuelle Zustand noch dazu passt – sonst null
        static string MatchingSet(int micTotal, int micMuted, int sndTotal, int sndMuted, bool camOn)
        {
            var p = Profiles.Find(Profiles.LastApplied);
            if (p == null) return null;
            var st = new SetState();
            Collect(p.Commands, st, 0);
            if (!Settings.CameraControl) { st.Cam = null; st.CamOn = null; }   // Kamera-Befehle werden dann übersprungen
            if (!st.Any) return null;   // nur Umschalt-Befehle o. Ä.: nicht prüfbar
            if (st.Playback != null && Audio.GetDefaultId(EDataFlow.eRender) != st.Playback) return null;
            if (st.Mic != null && Audio.GetDefaultId(EDataFlow.eCapture) != st.Mic) return null;
            if (st.MicMuted.HasValue && (st.MicMuted.Value ? micTotal == 0 || micMuted < micTotal : micMuted > 0)) return null;
            if (st.SoundMuted.HasValue && (st.SoundMuted.Value ? sndTotal == 0 || sndMuted < sndTotal : sndMuted > 0)) return null;
            if (st.CamOn.HasValue && st.CamOn.Value != camOn) return null;
            if (st.Cam != null)
            {
                var active = Cameras.ActiveSingle(Cameras.Cached());
                if (active == null || active.Id != st.Cam) return null;
            }
            return p.Name;
        }

        // Rechtsklick: Panel (eigenes Fenster) oder klassisches Menü
        void ApplyTrayStyle()
        {
            foreach (var ni in icons.Values) ni.ContextMenuStrip = TrayStyle.Current == TrayStyle.Menu ? trayMenu : null;
            if (TrayStyle.Current == TrayStyle.Menu && quickPanel != null && !quickPanel.IsDisposed) quickPanel.Hide();
        }

        void ShowQuickPanel()
        {
            if (quickPanel == null || quickPanel.IsDisposed)
                quickPanel = new QuickPanel(RunTop, RunSetByName, ShowProfiles, ShowSettings, Quit);
            if (quickPanel.Visible) { quickPanel.Hide(); return; }
            // Klick aufs Symbol bei offenem Panel schließt es (Deaktivieren kam schon davor)
            if ((DateTime.Now - quickPanel.HiddenAt).TotalMilliseconds < 300) return;
            quickPanel.ShowNearTray();
        }

        // Menütexte in der aktuellen Sprache, passend zum aktuellen Zustand
        void UpdateMenuTexts()
        {
            // Schalter: an = mindestens ein Gerät der Gruppe ist an
            int t, m;
            Audio.GetMicMuteState(out t, out m);
            bool micsOn = m < t;
            Audio.GetMuteState(EDataFlow.eRender, out t, out m);
            bool soundOn = m < t;
            bool cam = Settings.CameraControl;
            bool camsOn = cam && Camera.IsOn && Cameras.Cached().Count > 0;
            // Kamerasteuerung aus: Kamera-Einträge ausblenden
            camItem.Visible = cam;
            camMenu.Visible = cam && !Settings.DeviceListsMenu;   // als Liste: Kameras direkt im Menü (FillDeviceItems)
            allItem.Text = Esc(L.T(cam ? "menu.all" : "menu.allNoCam"));
            allItem.Checked = micsOn || soundOn || camsOn;
            micItem.Text = Esc(L.T("menu.mics") + (LiveUse.Mic ? " – " + L.T("tip.live") : ""));
            micItem.Checked = micsOn;
            soundItem.Text = Esc(L.T("menu.sound"));
            soundItem.Checked = soundOn;
            camItem.Text = Esc(L.T("menu.cams") + (LiveUse.Cam ? " – " + L.T("tip.live") : ""));
            camItem.Checked = camsOn;
            setsMenu.Text = Esc(L.T("menu.sets"));
            camMenu.Text = Esc(L.T("menu.camera"));
            settingsItem.Text = Esc(L.T("menu.settings"));
            quitItem.Text = Esc(L.T("menu.quit"));
        }

        // Nach einem Sprachwechsel: offene Fenster schließen, Einstellungen neu öffnen
        void OnLanguageChanged()
        {
            if (settingsForm != null && !settingsForm.IsDisposed) settingsForm.Close();
            if (quickPanel != null && !quickPanel.IsDisposed) quickPanel.Close();
            UpdateMenuTexts();
            Refresh();
            ShowSettings();
        }

        void ToggleAdminAutostart()
        {
            if (adminTask)
            {
                string delError;
                adminTask = !AdminAutostart.Delete(out delError);
                if (adminTask)
                {
                    ShowSummary(new List<Note> { new Note(delError == null ? L.T("admin.notRemoved") : L.T("admin.removeFailed", delError), Orange, true) });
                    return;
                }
                // der Admin-Start hatte den normalen Autostart ersetzt – jetzt wieder normal mit Windows starten
                Autostart.Enabled = true;
                ShowSummary(new List<Note> { new Note(L.T("admin.removed"), Blue, false) });
                // diese Instanz behält ihre Admin-Rechte bis zum Neustart – anbieten, gleich ohne neu zu starten
                if (Elevation.IsElevated && Dialogs.Ask(null, AppName, L.T("admin.removedRestart"), L.T("admin.restart"), L.T("admin.later")))
                {
                    if (AdminAutostart.RestartUnelevated()) Quit();
                }
                return;
            }
            string error;
            if (!AdminAutostart.Create(out error))
            {
                ShowSummary(new List<Note> { new Note(error == null ? L.T("admin.notCreated") : L.T("admin.createFailed", error), Orange, true) });
                return;
            }
            adminTask = true;
            Autostart.Enabled = false;   // normaler Autostart wird dann nicht mehr gebraucht
            if (!Elevation.IsElevated && Dialogs.Ask(null, AppName,
                    L.T("admin.created"), L.T("admin.restart"), L.T("admin.later")))
            {
                if (AdminAutostart.RestartElevated()) Quit();
            }
        }

        static List<Command> One(string type) { return new List<Command> { new Command(type) }; }

        // Menüeintrag mit Ein/Aus-Schalter, der den angegebenen Umschalt-Befehl ausführt
        ToolStripMenuItem MakeSwitch(string toggleCommand)
        {
            return MakeSwitch(() => RunTop(One(toggleCommand)));
        }

        // Menüeintrag mit Ein/Aus-Schalter und beliebiger Aktion
        ToolStripMenuItem MakeSwitch(Action toggle)
        {
            return new ToolStripMenuItem("", null, (s, e) =>
            {
                toggle();
                UpdateMenuTexts();               // Schalter im offenen Menü sofort aktualisieren
                if (trayMenu != null) trayMenu.Invalidate(true);
            })
            {
                Tag = ModernRenderer.SwitchTag,
                ShortcutKeyDisplayString = ModernRenderer.SwitchSpace,
                ShowShortcutKeys = true
            };
        }

        // ---------- Befehle ausführen ----------

        void RunTop(List<Command> cmds)
        {
            if (cmds == null || cmds.Count == 0) return;
            var notes = ExecuteList(cmds, 0);
            appTipTime = DateTime.MinValue;
            Refresh();
            ShowSummary(notes);
        }

        // Set direkt ausführen (z. B. "Testen" im Sets-Fenster mit noch nicht gespeicherten Befehlen)
        void RunProfileTop(Profile p)
        {
            var notes = new List<Note> { RunProfile(p, 0) };
            appTipTime = DateTime.MinValue;
            Refresh();
            ShowSummary(notes);
        }

        void RunSetByName(string name)
        {
            RunTop(new List<Command> { new Command(Commands.SetRun, name, "") });
        }

        List<Note> ExecuteList(List<Command> cmds, int depth)
        {
            var notes = new List<Note>();
            foreach (var c in cmds)
            {
                Note n;
                try { n = ExecuteOne(c, depth); }
                catch (Exception) { n = new Note(L.T("note.error", c.Label), Orange, true); }
                if (n != null) notes.Add(n);
            }
            return notes;
        }

        Note ExecuteOne(Command c, int depth)
        {
            int total, muted;
            switch (c.Type)
            {
                case Commands.MicToggle:
                    Audio.GetMicMuteState(out total, out muted);
                    if (total == 0) return new Note(L.T("note.noMic"), Color.Gray, false, Glyph.Mic, false);
                    return SetMics(muted < total);
                case Commands.MicMute: return SetMics(true);
                case Commands.MicUnmute: return SetMics(false);
                case Commands.MicNext: return NextDevice(EDataFlow.eCapture);
                case Commands.MicUse: return UseDevice(EDataFlow.eCapture, c);
                case Commands.MicVolume: return SetVolume(EDataFlow.eCapture, c);

                case Commands.SoundToggle:
                    Audio.GetMuteState(EDataFlow.eRender, out total, out muted);
                    if (total == 0) return new Note(L.T("note.noPlayback"), Color.Gray, false, Glyph.Speaker, false);
                    return SetSound(muted < total);
                case Commands.SoundMute: return SetSound(true);
                case Commands.SoundUnmute: return SetSound(false);
                case Commands.PlaybackNext: return NextDevice(EDataFlow.eRender);
                case Commands.PlaybackUse: return UseDevice(EDataFlow.eRender, c);
                case Commands.PlaybackVolume: return SetVolume(EDataFlow.eRender, c);

                case Commands.CamToggle:
                case Commands.CamOff:
                case Commands.CamOn:
                case Commands.CamNext:
                case Commands.CamUse:
                case Commands.CamEnableDevices:
                    if (!Settings.CameraControl)   // Befehl bleibt im Set erhalten, wird nur übersprungen
                        return new Note(L.T("note.camSkipped"), Color.Gray, false, Glyph.Camera, false);
                    return RunCameraCommand(c);
                default: return RunOtherCommand(c, depth);
            }
        }

        Note RunCameraCommand(Command c)
        {
            switch (c.Type)
            {
                case Commands.CamToggle: return SetCams(!Camera.IsOn);
                case Commands.CamOff: return SetCams(false);
                case Commands.CamOn: return SetCams(true);
                case Commands.CamNext: return NextCamera();
                case Commands.CamUse: return UseCamera(c);
                case Commands.CamEnableDevices:
                {
                    bool privacyBefore = Camera.PrivacyAllowed;
                    Camera.SetPrivacy(true);
                    if (Cameras.EnableAll(Cameras.List())) return new Note(L.T("note.camDevicesEnabled"), Green, false, Glyph.Camera, true);
                    Camera.SetPrivacy(privacyBefore);   // abgelehnt: alles wie vorher
                    return new Note(L.T("note.camEnableCancelled"), Orange, true);
                }
                default: return null;
            }
        }

        Note RunOtherCommand(Command c, int depth)
        {
            int total, muted;
            switch (c.Type)
            {
                case Commands.PrivacyToggle:
                    // ohne Kamerasteuerung bleibt nur der Mikrofon-Teil
                    if (!Settings.CameraControl) return ExecuteOne(new Command(Commands.MicToggle), depth);
                    Audio.GetMicMuteState(out total, out muted);
                    bool off = !(muted == total && !Camera.IsOn);   // irgendetwas an → alles aus
                    wantMuted = off;
                    Audio.SetMicMuteAll(off);
                    string camWarn = Camera.Set(!off);
                    if (camWarn != null) return new Note(L.T(off ? "note.micsMutedWarn" : "note.micsOnWarn", camWarn), Orange, true);
                    return new Note(L.T(off ? "note.privacyOff" : "note.privacyOn"), off ? Red : Green, false, Glyph.Power, !off);

                case Commands.AllToggle: return SetAll(!AnythingOn());
                case Commands.AllOff: return SetAll(false);
                case Commands.AllOn: return SetAll(true);

                case Commands.SetNext: return NextSet(depth);
                case Commands.SetRun:
                    var profile = Profiles.Find(c.Arg);
                    return profile == null
                        ? new Note(L.T("note.setNotFound", c.Arg), Orange, true)
                        : RunProfile(profile, depth);

                case Commands.PanelOpen: ShowPanel(); return null;
                default: return null;
            }
        }

        // Ist irgendetwas an – ein Mikrofon, ein Wiedergabegerät oder eine Kamera?
        bool AnythingOn()
        {
            int t, m;
            Audio.GetMicMuteState(out t, out m);
            if (m < t) return true;
            Audio.GetMuteState(EDataFlow.eRender, out t, out m);
            if (m < t) return true;
            return Settings.CameraControl && Camera.IsOn && Cameras.Cached().Count > 0;
        }

        Note SetAll(bool on)
        {
            wantMuted = !on;
            wantSoundMuted = !on;
            Audio.SetMicMuteAll(!on);
            Audio.SetMuteAll(EDataFlow.eRender, !on);
            string warn = Settings.CameraControl ? Camera.Set(on) : null;
            if (warn != null) return new Note(L.T(on ? "note.allOnWarn" : "note.allOffWarn", warn), Orange, true);
            return new Note(L.T(on ? "note.allOn" : "note.allOff"), on ? Green : Red, false, Glyph.Power, on);
        }

        Note SetMics(bool mute)
        {
            wantMuted = mute;
            Audio.SetMicMuteAll(mute);
            if (Audio.List(EDataFlow.eCapture).Count == 0) return new Note(NoDeviceNote(EDataFlow.eCapture), Color.Gray, false, Glyph.Mic, false);
            return new Note(L.T(mute ? "note.micsMuted" : "note.micsOn"), mute ? Red : Green, false, Glyph.Mic, !mute);
        }

        Note SetSound(bool mute)
        {
            wantSoundMuted = mute;
            Audio.SetMuteAll(EDataFlow.eRender, mute);
            if (Audio.List(EDataFlow.eRender).Count == 0) return new Note(NoDeviceNote(EDataFlow.eRender), Color.Gray, false, Glyph.Speaker, false);
            return new Note(L.T(mute ? "note.soundMuted" : "note.soundOn"), mute ? Red : Green, false, Glyph.Speaker, !mute);
        }

        Note SetCams(bool on)
        {
            if (Cameras.List().Count == 0) return new Note(L.T("note.camNone"), Color.Gray, false, Glyph.Camera, false);
            string warn = Camera.Set(on);
            if (warn != null) return new Note(warn, Orange, true);
            return new Note(L.T(on ? "note.camsOn" : "note.camsOff"), on ? Green : Red, false, Glyph.Camera, on);
        }

        static Glyph FlowGlyph(EDataFlow flow) { return flow == EDataFlow.eRender ? Glyph.Speaker : Glyph.Mic; }
        static string DeviceNote(EDataFlow flow, string name) { return L.T(flow == EDataFlow.eRender ? "note.playback" : "note.mic", ShortName(name)); }
        static string NoDeviceNote(EDataFlow flow) { return L.T(flow == EDataFlow.eRender ? "note.playbackNone" : "note.micNone"); }

        Note NextDevice(EDataFlow flow)
        {
            var devices = Audio.List(flow);
            if (devices.Count == 0) return new Note(NoDeviceNote(flow), Color.Gray, false, FlowGlyph(flow), false);
            int i = devices.FindIndex(d => d.IsDefault);
            var next = devices[(i + 1) % devices.Count];
            Audio.SetDefault(next.Id);
            return new Note(DeviceNote(flow, next.Name), Blue, false, FlowGlyph(flow), true);
        }

        Note UseDevice(EDataFlow flow, Command c)
        {
            if (!Audio.List(flow).Exists(d => d.Id == c.Arg))
                return new Note(L.T("note.notConnected", ShortName(c.ArgName)), Orange, true) { Missing = 1 };
            Audio.SetDefault(c.Arg);
            return new Note(DeviceNote(flow, c.ArgName), Blue, false, FlowGlyph(flow), true);
        }

        Note SetVolume(EDataFlow flow, Command c)
        {
            string id = Audio.GetDefaultId(flow);
            if (id == null) return new Note(NoDeviceNote(flow), Color.Gray, false, FlowGlyph(flow), false);
            int v;
            int.TryParse(c.Arg, out v);
            Audio.SetVolumePercent(id, v);
            return new Note(L.T(flow == EDataFlow.eRender ? "note.volumePlayback" : "note.volumeMic", v), Blue, false, FlowGlyph(flow), true);
        }

        Note NextCamera()
        {
            bool privacyBefore = Camera.PrivacyAllowed;
            Camera.SetPrivacy(true);
            var cams = Cameras.List();
            if (cams.Count == 0) return new Note(L.T("note.noCamera"), Color.Gray, false, Glyph.Camera, false);
            if (cams.Count == 1) return new Note(L.T("note.oneCamera"), Color.Gray, false, Glyph.Camera, true);
            var active = Cameras.ActiveSingle(cams);
            int i = active == null ? -1 : cams.FindIndex(x => x.Id == active.Id);
            var target = cams[(i + 1) % cams.Count];
            if (Cameras.ActivateOnly(target.Id, cams)) return new Note(L.T("note.camera", target.Name), Blue, false, Glyph.Camera, true);
            Camera.SetPrivacy(privacyBefore);   // abgelehnt: alles wie vorher
            return new Note(L.T("note.camSwitchCancelled"), Orange, true);
        }

        Note UseCamera(Command c)
        {
            bool privacyBefore = Camera.PrivacyAllowed;
            Camera.SetPrivacy(true);
            var cams = Cameras.List();
            var target = cams.Find(x => x.Id == c.Arg);
            if (target == null) { Camera.SetPrivacy(privacyBefore); return new Note(L.T("note.notConnected", ShortName(c.ArgName)), Orange, true) { Missing = 1 }; }
            var active = Cameras.ActiveSingle(cams);
            bool alreadyOnly = (active != null && active.Id == target.Id) || (cams.Count == 1 && target.Enabled);
            if (alreadyOnly || Cameras.ActivateOnly(target.Id, cams))
                return new Note(L.T("note.camera", target.Name), Blue, false, Glyph.Camera, true);
            Camera.SetPrivacy(privacyBefore);   // abgelehnt: alles wie vorher
            return new Note(L.T("note.camSwitchCancelled"), Orange, true);
        }

        Note NextSet(int depth)
        {
            var sets = Profiles.Load();
            if (sets.Count == 0) return new Note(L.T("note.noSets"), Color.Gray, false, Glyph.Set, true);
            string last = Profiles.LastApplied;
            int i = sets.FindIndex(p => p.Name == last);
            return RunProfile(sets[(i + 1) % sets.Count], depth);
        }

        Note RunProfile(Profile p, int depth)
        {
            if (depth >= 3) return new Note(L.T("note.setTooDeep", p.Name), Orange, true);
            Profiles.LastApplied = p.Name;
            var sub = ExecuteList(p.Commands, depth + 1);
            var warnings = sub.FindAll(n => n.Warn);
            var note = warnings.Count == 0
                ? new Note(L.T("note.set", p.Name), Blue, false, Glyph.Set, true)
                : new Note(L.T("note.set", p.Name), Orange, true);
            note.Details = DetailLines(sub);
            if (warnings.Count > 0)
            {
                // Hinweis als zweite Zeile: ein Hinweis wörtlich, mehrere nur als Anzahl (sonst wird die Zeile endlos lang
                // und Namen werden abgeschnitten – die Einzelheiten zeigt die ausführliche Anzeige)
                int missing = 0;
                bool allMissing = warnings.TrueForAll(n => n.Missing > 0);
                foreach (var w in warnings) missing += w.Missing;
                if (allMissing) note.Missing = missing;
                note.Sub = warnings.Count == 1 ? warnings[0].FullText
                    : allMissing ? L.T("note.setMissing", missing)
                    : L.T("note.setWarnings", warnings.Count);
            }
            return note;
        }

        // Jede Meldung eine Zeile; Schritte verschachtelter Sets eingerückt darunter
        static List<OverlayLine> DetailLines(List<Note> notes)
        {
            var lines = new List<OverlayLine>();
            foreach (var n in notes)
            {
                lines.Add(new OverlayLine
                {
                    Text = n.Text, Icon = n.Icon == Glyph.None ? Glyph.Check : n.Icon, Color = n.Color, Active = n.Active,
                    Dim = n.Color == Color.Gray
                });
                if (n.Details != null)
                    foreach (var d in n.Details)
                        lines.Add(new OverlayLine { Text = d.Text, Icon = d.Icon, Color = d.Color, Active = d.Active, Dim = d.Dim, Indent = d.Indent + 1 });
            }
            return lines;
        }

        // Farbe für die Meldungen: Windows-Akzentfarbe oder Farbe der Tray-Symbole (bei Stil "Windows (schlicht)"
        // haben die Symbole keine Farbe – dann ebenfalls Akzentfarbe); zu helle Farben abdunkeln (weißes Symbol im Kreis)
        static Color MessageIconColor()
        {
            // unverändert – bei hellen Farben wird stattdessen das Symbol dunkel (Overlay.GlyphOn), wie bei Windows
            return Settings.OverlayColors == "icon" && TrayIcons.Colored ? TrayIcons.IconColor : Palette.AccentBase;
        }

        // feste Ampel-/Hinweisfarben: Symbol darauf bleibt weiß
        public static bool IsFixedColor(Color c)
        {
            return c == Red || c == Green || c == Blue || c == Orange || c == LiveRed || c == OffGray || c == Color.Gray;
        }

        // Akzent- oder Symbolfarbe: an (grün) und Gerät/Wert (blau) in dieser Farbe, aus (rot) grau;
        // Hinweise (orange), "wird benutzt" (LiveRed) und gedämpfte Zeilen bleiben
        static Color MapColor(Color c, Color icon)
        {
            if (c == Green || c == Blue) return icon;
            if (c == Red) return OffGray;
            return c;
        }

        static void ApplyMessageColors(List<Note> notes)
        {
            if (Settings.OverlayColors == "traffic") return;
            Color icon = MessageIconColor();
            foreach (var n in notes)
            {
                n.Color = MapColor(n.Color, icon);
                if (n.Details != null) foreach (var d in n.Details) d.Color = MapColor(d.Color, icon);
            }
        }

        void ShowSummary(List<Note> notes)
        {
            if (notes.Count == 0 || !Settings.ShowOverlay) return;
            ApplyMessageColors(notes);
            bool detailed = Settings.OverlayDetails;
            string text, sub = null;
            List<OverlayLine> details = null;
            Color color;
            Glyph icon;
            bool active;
            if (notes.Count == 1)
            {
                text = notes[0].Text; color = notes[0].Color; icon = notes[0].Icon; active = notes[0].Active;
                if (detailed) details = notes[0].Details;
                // ausführlich stehen die Hinweise schon in den Zeilen darunter – dann ohne zweite Zeile
                if (details == null || details.Count == 0) sub = notes[0].Sub;
            }
            else
            {
                if (detailed)
                {
                    // ausführlich: Überschrift mit Anzahl, darunter jeder Schritt in einer Zeile
                    text = L.T("note.commands", notes.Count);
                    details = DetailLines(notes);
                }
                else
                {
                    var parts = notes.GetRange(0, Math.Min(3, notes.Count)).ConvertAll(n => n.FullText);
                    text = string.Join(" · ", parts.ToArray()) + (notes.Count > 3 ? " · …" : "");
                }
                var warn = notes.Find(n => n.Warn);
                if (warn != null) { color = Orange; icon = Glyph.Warning; active = true; }
                else
                {
                    Color first = notes[0].Color;
                    Glyph firstIcon = notes[0].Icon;
                    color = notes.TrueForAll(n => n.Color == first) ? first : Settings.OverlayColors != "traffic" ? MessageIconColor() : Blue;
                    icon = notes.TrueForAll(n => n.Icon == firstIcon) ? firstIcon : Glyph.Power;
                    active = notes.TrueForAll(n => n.Active);
                }
            }
            overlay.ShowMessage(text, sub, details, color, icon, active);
        }

        // Beispielmeldung, wenn in den Einstellungen Position, Größe, Dauer oder Ausführlichkeit geändert wird
        public static bool PreviewWarning;   // nächste Vorschau als Hinweis (für die Effekt-Einstellung)

        void PreviewOverlay()
        {
            if (PreviewWarning)
            {
                PreviewWarning = false;
                var missing = new Note(L.T("note.notConnected", "Beyer MMX 330"), Orange, true) { Missing = 1 };
                var w = new Note(L.T("note.set", L.T("settings.overlay.sample")), Orange, true) { Sub = missing.Text, Missing = 1 };
                w.Details = DetailLines(new List<Note>
                {
                    missing,
                    new Note(L.T("note.volumePlayback", 60), Blue, false, Glyph.Speaker, true),
                    new Note(L.T("note.micsOn"), Green, false, Glyph.Mic, true)
                });
                ShowSummary(new List<Note> { w });
                return;
            }
            var n = new Note(L.T("note.set", L.T("settings.overlay.sample")), Blue, false, Glyph.Set, true);
            n.Details = DetailLines(new List<Note>
            {
                new Note(L.T("note.camsOff"), Red, false, Glyph.Camera, false),
                new Note(L.T("note.volumePlayback", 60), Blue, false, Glyph.Speaker, true),
                new Note(L.T("note.micsOn"), Green, false, Glyph.Mic, true)
            });
            ShowSummary(new List<Note> { n });
        }

        // ---------- Menüs ----------

        static ToolStripMenuItem MakeSubmenu(Action<ToolStripMenuItem> fill)
        {
            var item = new ToolStripMenuItem("");
            item.DropDown.ShowItemToolTips = true;
            Theme.StyleDropDown(item.DropDown);
            item.DropDownItems.Add("…");   // Platzhalter, damit der Pfeil erscheint
            item.DropDownOpening += (s, e) => { item.DropDownItems.Clear(); fill(item); };
            return item;
        }

        // Wiedergabegeräte und Mikrofone als Liste direkt im Menü (ein Klick statt Untermenü):
        // Überschrift, darunter die Geräte; das aktuelle Standardgerät mit Akzentstrich
        // Menü auf den aktuellen Stand bringen (beim Rechtsklick-Druck und nochmal beim Öffnen – dann ohne Größenänderung)
        // Schutz gegen erneuten Aufruf während des Füllens: Die Geräteabfrage (COM) kann Fensternachrichten
        // verarbeiten – dabei kam "Opening" dazwischen und die Geräte standen doppelt im Menü
        bool preparingMenu;

        void PrepareMenu()
        {
            if (trayMenu == null || preparingMenu) return;
            preparingMenu = true;
            try
            {
                Palette.Refresh();   // Hell/Dunkel bei jedem Öffnen neu prüfen
                UpdateMenuTexts();
                FillDeviceItems(trayMenu);
            }
            finally { preparingMenu = false; }
        }

        void FillDeviceItems(ContextMenuStrip menu)
        {
            // erst alle Geräte abfragen (in neue Liste), dann in einem Zug alte Einträge ersetzen
            var old = new List<ToolStripItem>(deviceItems);
            deviceItems.Clear();
            Action swap = () =>
            {
                menu.SuspendLayout();
                foreach (var it in old) { menu.Items.Remove(it); it.Dispose(); }
                int at = menu.Items.IndexOf(camMenu) + 1;
                for (int i = 0; i < deviceItems.Count; i++) menu.Items.Insert(at + i, deviceItems[i]);
                menu.ResumeLayout();
            };
            if (!Settings.DeviceListsMenu)
            {
                // zum Aufklappen: je ein Untermenü für Kamera, Wiedergabegerät und Mikrofon; ohne Gerät statt Untermenü eine
                // Zeile mit "nicht gefunden". Wie bei der Liste: leere Gruppen zusammen oben, dann die übrigen.
                // (Das feste Kamera-Untermenü camMenu bleibt dafür ausgeblendet – die Kamera muss mitsortiert werden.)
                camMenu.Visible = false;
                var empties = new List<ToolStripItem>();
                var subs = new List<ToolStripItem>();
                if (Settings.CameraControl)
                {
                    string camTitle = Esc(L.T("menu.camera"));
                    if (Cameras.Cached().Count == 0) empties.Add(new HeaderMenuItem(camTitle, L.T("qp.notFound")) { Bold = false });
                    else { var cs = MakeSubmenu(FillCameraMenu); cs.Text = camTitle; subs.Add(cs); }
                }
                foreach (var flow in new[] { EDataFlow.eRender, EDataFlow.eCapture })
                {
                    var f = flow;
                    string title = Esc(L.T(flow == EDataFlow.eRender ? "menu.playback" : "menu.mic"));
                    if (Audio.List(flow).Count == 0) { empties.Add(new HeaderMenuItem(title, L.T("qp.notFound")) { Bold = false }); continue; }
                    var sub = MakeSubmenu(m => FillDeviceSubmenu(m, f));
                    sub.Text = title;
                    subs.Add(sub);
                }
                deviceItems.AddRange(empties);   // einzeilig – kein Trennstrich zu den Untermenüs nötig
                deviceItems.AddRange(subs);
                deviceItems.Add(new ToolStripSeparator());
                swap();
                return;
            }
            // Gruppen Kamera, Wiedergabe, Mikrofon als Liste. Leere Gruppen ("… nicht gefunden") stehen zusammen oben
            // als ein Block, danach die Gruppen mit Geräten, jeweils mit Trennstrich dazwischen
            var empty = new List<ToolStripItem>();
            var groups = new List<List<ToolStripItem>>();
            if (Settings.CameraControl)
            {
                if (Cameras.Cached().Count == 0) empty.Add(new HeaderMenuItem(Esc(L.T("menu.camera")), L.T("qp.notFound")));
                else
                {
                    var g = new List<ToolStripItem> { new HeaderMenuItem(Esc(L.T("menu.camera")), null) };
                    g.AddRange(CameraChoiceItems());
                    groups.Add(g);
                }
            }
            foreach (var flow in new[] { EDataFlow.eRender, EDataFlow.eCapture })
            {
                var devices = Audio.List(flow);
                string title = Esc(L.T(flow == EDataFlow.eRender ? "menu.playback" : "menu.mic"));
                if (devices.Count == 0) { empty.Add(new HeaderMenuItem(title, L.T("qp.notFound"))); continue; }
                var g = new List<ToolStripItem> { new HeaderMenuItem(title, null) };
                string type = flow == EDataFlow.eRender ? Commands.PlaybackUse : Commands.MicUse;
                var shown = DeviceNames.Short(devices.ConvertAll(x => x.Name));
                foreach (var d in devices)
                {
                    var dev = d;
                    var item = new ToolStripMenuItem(Esc(shown[devices.IndexOf(d)])) { Checked = d.IsDefault, Tag = ModernRenderer.ChoiceTag };
                    if (shown[devices.IndexOf(d)] != d.Name) item.ToolTipText = d.Name;   // voller Name
                    item.Click += (s, e) => RunTop(new List<Command> { new Command(type, dev.Id, dev.Name) });
                    g.Add(item);
                }
                groups.Add(g);
            }
            if (empty.Count > 0) groups.Insert(0, empty);
            foreach (var grp in groups)
            {
                if (deviceItems.Count > 0) deviceItems.Add(new ToolStripSeparator());
                deviceItems.AddRange(grp);
            }
            deviceItems.Add(new ToolStripSeparator());
            swap();
        }

        void FillDeviceSubmenu(ToolStripMenuItem menu, EDataFlow flow)
        {
            var devices = Audio.List(flow);
            if (devices.Count == 0)
            {
                menu.DropDownItems.Add(new ToolStripMenuItem(Esc(L.T("common.noDevice"))) { Enabled = false });
                return;
            }
            string type = flow == EDataFlow.eRender ? Commands.PlaybackUse : Commands.MicUse;
            var shown = DeviceNames.Short(devices.ConvertAll(x => x.Name));
            foreach (var d in devices)
            {
                var dev = d;
                var item = new ToolStripMenuItem(Esc(shown[devices.IndexOf(d)])) { Checked = d.IsDefault, Tag = ModernRenderer.ChoiceTag };
                if (shown[devices.IndexOf(d)] != d.Name) item.ToolTipText = d.Name;   // voller Name
                item.Click += (s, e) => RunTop(new List<Command> { new Command(type, dev.Id, dev.Name) });
                menu.DropDownItems.Add(item);
            }
        }

        void FillCameraMenu(ToolStripMenuItem menu)
        {
            foreach (var item in CameraChoiceItems()) menu.DropDownItems.Add(item);
        }

        // Kamera-Auswahl fürs Menü: jede Kamera ("nur diese"), bei mehreren "Alle Kameras"; markiert wie im Panel
        List<ToolStripItem> CameraChoiceItems()
        {
            var items = new List<ToolStripItem>();
            var cams = Cameras.Cached();   // höchstens 5 s alt – Menü öffnet ohne Verzögerung
            if (cams.Count == 0)
            {
                items.Add(new ToolStripMenuItem(Esc(L.T("menu.noCamera"))) { Enabled = false });
                return items;
            }
            var names = Cameras.ChoiceNames(cams);
            int chosen = Cameras.ChoiceIndex(cams);
            for (int i = 0; i < names.Count; i++)
            {
                var cmd = Cameras.ChoiceCommand(cams, i);
                var item = new ToolStripMenuItem(Esc(names[i]))
                {
                    Checked = i == chosen,
                    Tag = ModernRenderer.ChoiceTag,
                    ToolTipText = cams.Count > 1 && i > 0 ? L.T("menu.cameraOnlyThis") : null
                };
                if (cams.Count > 1 && i != chosen) item.Click += (s, e) => RunTop(new List<Command> { cmd });
                items.Add(item);
            }
            return items;
        }

        void FillSetMenu(ToolStripMenuItem menu)
        {
            var sets = Profiles.Load();
            string last = Profiles.LastApplied;
            if (sets.Count == 0)
                menu.DropDownItems.Add(new ToolStripMenuItem(Esc(L.T("menu.noSets"))) { Enabled = false });
            foreach (var p in sets)
            {
                var name = p.Name;
                var lines = p.Commands.ConvertAll(x => x.Label);
                var item = new ToolStripMenuItem(Esc(p.Name))
                {
                    Checked = p.Name == last,
                    Tag = ModernRenderer.ChoiceTag,
                    ToolTipText = lines.Count == 0 ? L.T("menu.setEmpty") : string.Join("\n", lines.ToArray())
                };
                item.Click += (s, e) => RunSetByName(name);
                menu.DropDownItems.Add(item);
            }
            menu.DropDownItems.Add(new ToolStripSeparator());
            menu.DropDownItems.Add(Esc(L.T("menu.editSets")), null, (s, e) => ShowProfiles(null));
        }

        // ---------- Fenster ----------

        // Befehl "Schnelleinstellungen öffnen" und Menüeintrag im kompakten Menü (früher eigenes Audio-Fenster)
        void ShowPanel()
        {
            ShowQuickPanel();
        }

        void ShowSettings()
        {
            if (settingsForm == null || settingsForm.IsDisposed) settingsForm = new SettingsForm(OnLanguageChanged, ApplyTrayStyle, ToggleAdminAutostart, () => adminTask, () => EnsureIcons(true), PreviewOverlay, RunProfileTop, () => ApplyHotkey(false), ResetSettingsPage);
            settingsForm.Show();
            settingsForm.Activate();
        }

        // Werte eines Reiters auf die Voreinstellung zurück (gespeicherte Werte entfernen), Einstellungen neu aufbauen.
        // Bleiben: Autostart, Kamerasteuerung und Admin-Start (braucht Admin-Rechte) sowie die Sets.
        void ResetSettingsPage(int page)
        {
            switch (page)
            {
                case 0:
                    Settings.Remove(Settings.Key, "Language", "ThemeMode", "HotkeyOn", "HotkeyKeys");
                    Settings.Remove(Bindings.Key, Bindings.Hotkey);
                    L.Load(L.Setting);   // Sprache wie Windows
                    if (quickPanel != null && !quickPanel.IsDisposed) quickPanel.Close();
                    UpdateMenuTexts();
                    break;
                case 1:
                    Settings.Remove(Settings.Key, "TrayIcons", "TrayHintOff", "TrayStyle", "DeviceLists", "DeviceListsPanel", "DeviceListsMenu",
                                    "IconLook", "IconAccentMark", "IconEffect", "IconColor", "IconColorCustom", "LiveWarning");
                    var clicks = new List<string>();
                    foreach (var k in TrayIcons.All) clicks.Add(TrayIcons.LeftClickTrigger(k));
                    Settings.Remove(Bindings.Key, clicks.ToArray());
                    break;
                case 2:
                    Settings.Remove(Settings.Key, "ShowOverlay", "OverlayPosition", "OverlaySize", "OverlayDuration", "OverlayDetails",
                                    "OverlayColors", "OverlayEffect", "OverlayEffectScope", "LiveMessages", "VolumeSound");
                    break;
                default: return;
            }
            Palette.Refresh();
            foreach (Form f in Application.OpenForms)
            {
                var mf = f as ModernForm;
                if (mf != null) mf.ApplyTheme();
            }
            ApplyTrayStyle();
            EnsureIcons(false);
            ApplyHotkey(false);
            Refresh();
            var pos = settingsForm != null && !settingsForm.IsDisposed ? settingsForm.Location : Point.Empty;
            if (settingsForm != null && !settingsForm.IsDisposed) settingsForm.Close();
            ShowSettings();
            settingsForm.ShowPage(page);
            if (pos != Point.Empty) settingsForm.Location = pos;
        }

        // Sets bearbeiten = Einstellungen, Reiter "Sets"
        void ShowProfiles(string select)
        {
            ShowSettings();
            settingsForm.ShowSets(select);
        }

        // ---------- Status ----------

        void Refresh()
        {
            int total, muted;
            Audio.GetMicMuteState(out total, out muted);
            // Stumm-Modus durchsetzen, z. B. wenn ein neues Mikro (Headset, Webcam) eingesteckt wird
            if (wantMuted && muted < total)
            {
                Audio.SetMicMuteAll(true);
                Audio.GetMicMuteState(out total, out muted);
            }
            // Ton stumm durchsetzen – auch für neu angeschlossene oder gewechselte Wiedergabegeräte
            int rTotal, rMuted;
            Audio.GetMuteState(EDataFlow.eRender, out rTotal, out rMuted);
            if (wantSoundMuted && rMuted < rTotal)
            {
                Audio.SetMuteAll(EDataFlow.eRender, true);
                rMuted = rTotal;
            }
            UpdateIcons(total, muted, rTotal, rMuted);
        }


        // Tastenkürzel (neu) anmelden – nach Start und nach Änderung in den Einstellungen; notify: Sprechblase, falls belegt
        void ApplyHotkey(bool notify)
        {
            if (hotkey != null) { hotkey.Dispose(); hotkey = null; }
            HotkeyWindow.Taken = false;
            if (!HotkeySetting.Enabled) return;
            uint mods, vk;
            HotkeySetting.Get(out mods, out vk);
            hotkey = new HotkeyWindow(() => RunTop(Bindings.Get(Bindings.Hotkey)), mods, vk);
            if (!hotkey.Registered && notify && FirstIcon() != null)
                FirstIcon().ShowBalloonTip(3000, AppName, L.T("tray.hotkeyTaken", HotkeySetting.Current), ToolTipIcon.Warning);
        }

        void Quit()
        {
            timer.Stop();
            if (hotkey != null) hotkey.Dispose();
            if (settingsForm != null && !settingsForm.IsDisposed) settingsForm.Close();
            if (quickPanel != null && !quickPanel.IsDisposed) quickPanel.Close();
            overlay.Dispose();
            foreach (var ni in icons.Values) { ni.Visible = false; ni.Dispose(); }
            LiveUse.Shutdown();
            ExitThread();
        }
    }

    // Ist ein NotifyIcon wirklich im Infobereich angemeldet? (Shell_NotifyIconGetRect schlägt fehl, wenn Windows es nicht kennt)
    static class TrayPresence
    {
        [StructLayout(LayoutKind.Sequential)]
        struct NOTIFYICONIDENTIFIER { public uint cbSize; public IntPtr hWnd; public uint uID; public Guid guidItem; }
        [StructLayout(LayoutKind.Sequential)]
        struct RECT { public int Left, Top, Right, Bottom; }
        [DllImport("shell32.dll")] static extern int Shell_NotifyIconGetRect(ref NOTIFYICONIDENTIFIER id, out RECT rect);

        static readonly FieldInfo WindowField = typeof(NotifyIcon).GetField("window", BindingFlags.NonPublic | BindingFlags.Instance);
        static readonly FieldInfo IdField = typeof(NotifyIcon).GetField("id", BindingFlags.NonPublic | BindingFlags.Instance);

        public static bool IsShown(NotifyIcon ni)
        {
            try
            {
                if (WindowField == null || IdField == null) return true;   // unbekannter Aufbau: nichts anfassen
                var w = WindowField.GetValue(ni) as NativeWindow;
                if (w == null || w.Handle == IntPtr.Zero) return true;
                var id = new NOTIFYICONIDENTIFIER { hWnd = w.Handle, uID = (uint)(int)IdField.GetValue(ni) };
                id.cbSize = (uint)Marshal.SizeOf(typeof(NOTIFYICONIDENTIFIER));
                RECT r;
                return Shell_NotifyIconGetRect(ref id, out r) == 0;
            }
            catch (Exception) { return true; }
        }
    }

    static class Program
    {
        public static bool StartedAtLogon;
        // Kennzeichen für Starts aus Autostart bzw. Aufgabenplanung
        public const string AutostartArg = "--autostart";

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint RegisterWindowMessage(string name);
        [DllImport("user32.dll")] static extern bool ChangeWindowMessageFilter(uint msg, uint flag);

        // Beim Anmelden startet die Aufgabe (Admin-Rechte) oft, bevor die Taskleiste da ist. Dann gingen die Symbole
        // verloren: Explorer meldet "TaskbarCreated", doch ein Programm mit Admin-Rechten bekommt diese Nachricht
        // von Explorer (ohne Admin-Rechte) nur, wenn es sie ausdrücklich zulässt. Zusätzlich auf die Taskleiste warten.
        static void PrepareTray(bool autostart)
        {
            try { ChangeWindowMessageFilter(RegisterWindowMessage("TaskbarCreated"), 1 /* MSGFLT_ADD */); } catch (Exception) { }
            if (!autostart) return;
            for (int i = 0; i < 120 && FindWindow("Shell_TrayWnd", null) == IntPtr.Zero; i++) Thread.Sleep(500);
        }

        static void ShowError(Exception ex)
        {
            MessageBox.Show(L.T("app.error", ex == null ? "?" : ex.ToString()),
                            L.T("app.errorTitle"), MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        [STAThread]
        static void Main()
        {
            Dpi.Init();   // vor dem ersten Fenster: scharfe Schrift bei Skalierung > 100 %
            Migration.Run();
            L.Init();
            bool isNew;
            Mutex mutex;
            try { mutex = new Mutex(true, "AVTrayController_SingleInstance", out isNew); }
            catch (UnauthorizedAccessException) { mutex = null; isNew = false; }   // läuft bereits mit Admin-Rechten
            using (mutex)
            {
                // Neustart mit Admin-Rechten: kurz warten, bis die alte Instanz beendet ist
                if (!isNew && mutex != null && Array.IndexOf(Environment.GetCommandLineArgs(), AutostartArg) >= 0)
                {
                    try { isNew = mutex.WaitOne(8000); }
                    catch (AbandonedMutexException) { isNew = true; }
                }
                if (!isNew)
                {
                    // beim Anmelden (Autostart, Aufgabenplanung) still beenden – Hinweis nur beim Start von Hand
                    if (Array.IndexOf(Environment.GetCommandLineArgs(), AutostartArg) < 0)
                        MessageBox.Show(L.T("app.running"),
                                        "AV Tray Controller", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                bool autostart = Array.IndexOf(Environment.GetCommandLineArgs(), AutostartArg) >= 0;
                StartedAtLogon = autostart;
                // Start von Hand bei eingerichtetem Admin-Start: über die Aufgabe mit Admin-Rechten neu starten.
                // Die Aufgabe übergibt --autostart, daher keine Schleife; die neue Instanz wartet, bis diese beendet ist.
                if (!autostart && AdminAutostart.RelaunchViaTask()) return;
                PrepareTray(autostart);
                Application.EnableVisualStyles();
                Application.ThreadException += (s, e) => ShowError(e.Exception);
                AppDomain.CurrentDomain.UnhandledException += (s, e) => ShowError(e.ExceptionObject as Exception);
                try { Application.Run(new TrayApp()); }
                catch (Exception ex) { ShowError(ex); }
            }
        }
    }
}
