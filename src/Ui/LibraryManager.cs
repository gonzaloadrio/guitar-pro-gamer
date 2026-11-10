using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;

namespace GuitarProGamer
{
    /// <summary>Library management: watched folders, Rocksmith folders to convert, hidden songs and converted songs.</summary>
    public partial class LibraryManager : ModalWindow
    {
        VBoxContainer _folders; Label _info; FileDialog _addDlg, _rsDlg;
        public event Action Changed;

        public LibraryManager(Main a) : base(a, I18n.T("Manage library"), new Vector2(720, 0))
        {
            Body.AddChild(UiSkin.Lbl(I18n.T("Song folders"), 16, UiSkin.Accent));
            Body.AddChild(UiSkin.Lbl(I18n.T("Every Guitar Pro (.gp3 .gp4 .gp5 .gpx .gp) and converted (.rsong) file in these folders appears in the song list."), 12, UiSkin.Dim).With(l => l.AutowrapMode = TextServer.AutowrapMode.WordSmart));
            var sc = new ScrollContainer { CustomMinimumSize = new Vector2(0, 150), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
            _folders = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill }; _folders.AddThemeConstantOverride("separation", 4);
            sc.AddChild(_folders); Body.AddChild(sc);
            Body.AddChild(UiSkin.Row(UiSkin.Btn(I18n.T("+ Add folder"), () => _addDlg.PopupCenteredRatio(0.7f), "folder")));
            Body.AddChild(new HSeparator());
            Body.AddChild(UiSkin.Lbl(I18n.T("Rocksmith songs (.psarc)"), 16, UiSkin.Accent));
            Body.AddChild(UiSkin.Lbl(I18n.T("Choose a folder (for example your Steam Rocksmith2014 or dlc folder): all its .psarc files are sent to the converter."), 12, UiSkin.Dim).With(l => l.AutowrapMode = TextServer.AutowrapMode.WordSmart));
            var steam = SteamRocksmith();
            var r = UiSkin.Row(UiSkin.Btn(I18n.T("Convert a folder…"), () => _rsDlg.PopupCenteredRatio(0.7f), "convert"));
            if (steam != "") r.AddChild(UiSkin.Btn(I18n.T("Use Steam folder"), () => ConvertFolder(steam)));
            Body.AddChild(r);
            Body.AddChild(new HSeparator());
            Body.AddChild(UiSkin.Lbl(I18n.T("Converted songs"), 16, UiSkin.Accent));
            _info = UiSkin.Lbl("", 13, UiSkin.Text); _info.AutowrapMode = TextServer.AutowrapMode.WordSmart; Body.AddChild(_info);
            Body.AddChild(UiSkin.Row(
                UiSkin.Btn(I18n.T("Open converted folder"), () => { DirAccess.MakeDirRecursiveAbsolute(SongCatalog.ConvDir()); OS.ShellOpen(SongCatalog.ConvDir()); }, "folder"),
                UiSkin.Btn(I18n.T("Restore hidden songs"), () => { Cfg.SetList("hidden_songs", new List<string>()); Refresh(); }),
                UiSkin.Btn(I18n.T("Rescan"), Refresh)));
            _addDlg = new FileDialog { FileMode = FileDialog.FileModeEnum.OpenDir, Access = FileDialog.AccessEnum.Filesystem, Title = I18n.T("Folder with songs (.gp3 .gp4 .gp5 .gpx .gp .rsong)") };
            _addDlg.DirSelected += p => { var d = Cfg.GetStrList("song_dirs"); if (!d.Contains(p)) { d.Add(p); Cfg.SetList("song_dirs", d); } Refresh(); };
            _rsDlg = new FileDialog { FileMode = FileDialog.FileModeEnum.OpenDir, Access = FileDialog.AccessEnum.Filesystem, Title = I18n.T("Choose a folder with .psarc files") };
            _rsDlg.DirSelected += ConvertFolder;
            AddChild(_addDlg); AddChild(_rsDlg);
        }

        static string SteamRocksmith()
        {
            foreach (var rel in new[] { ".local/share/Steam/steamapps/common/Rocksmith2014", ".steam/steam/steamapps/common/Rocksmith2014" })
            {
                string p = Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile), rel);
                if (Directory.Exists(p)) return p;
            }
            return "";
        }

        void ConvertFolder(string dir)
        {
            var files = Directory.GetFiles(dir, "*.psarc", SearchOption.AllDirectories)
                .Where(f => !new[] { "audio.psarc", "cache.psarc", "crowd.psarc", "gears.psarc", "songs.psarc", "xbox360.psarc", "dlc.psarc" }.Contains(Path.GetFileName(f).ToLowerInvariant())).ToList();
            Close();
            app.Dialogs.Conv.Open();
            app.Dialogs.Conv.AddFiles(files);
        }

        public override void OnOpen() { Refresh(); }

        void Refresh()
        {
            foreach (var c in _folders.GetChildren()) c.QueueFree();
            var dirs = Cfg.GetStrList("song_dirs");
            if (dirs.Count == 0) _folders.AddChild(UiSkin.Lbl(I18n.T("No folders added yet."), 13, UiSkin.Dim));
            foreach (var d in dirs)
            {
                string dd = d;
                int n = Directory.Exists(dd) ? Directory.GetFiles(dd).Count(f => SongLoader.Supported.Contains(f.GetExtension().ToLowerInvariant())) : 0;
                var l = UiSkin.Lbl($"{dd}   ({I18n.F("%d songs", n)})", 13, Directory.Exists(dd) ? UiSkin.Text : UiSkin.Red);
                l.SizeFlagsHorizontal = SizeFlags.ExpandFill; l.ClipText = true;
                _folders.AddChild(UiSkin.Row(l, UiSkin.IconBtn("trash", I18n.T("Remove from library"), () => { var x = Cfg.GetStrList("song_dirs"); x.Remove(dd); Cfg.SetList("song_dirs", x); Refresh(); }, false, 36, 30)));
            }
            string conv = SongCatalog.ConvDir();
            int c2 = Directory.Exists(conv) ? Directory.GetDirectories(conv).Count(x => File.Exists(Path.Combine(x, "cancion.rsong"))) : 0;
            _info.Text = I18n.F("%d converted songs in %s", c2, conv) + "   ·   " + I18n.F("%d hidden", Cfg.GetStrList("hidden_songs").Count);
            Changed?.Invoke();
        }
    }
}
