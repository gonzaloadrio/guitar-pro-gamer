using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace GuitarProGamer
{
    /// <summary>Library management: watched folders, Rocksmith folders to convert, hidden songs and converted songs.</summary>
    public partial class LibraryManager : ModalWindow
    {
        VBoxContainer _folders; Label _info; FileDialog _addDlg, _rsDlg;
        public bool Changed { get; private set; }
        int _revision;

        public LibraryManager(Main a) : base(a, I18n.T("Manage library"), new Vector2(800, 0))
        {
            Body.AddChild(Stage.Heading(I18n.T("Song folders"), 21, Stage.Mint));
            Body.AddChild(UiSkin.Lbl(I18n.T("The library lists Guitar Pro, converted songs (.rsong) and Rocksmith packages (.psarc) in these folders. It also checks the Steam dlc folder."), 12, Stage.Muted).With(l => l.AutowrapMode = TextServer.AutowrapMode.WordSmart));
            var sc = new ScrollContainer { CustomMinimumSize = new Vector2(0, 150), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
            _folders = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill }; _folders.AddThemeConstantOverride("separation", 4);
            sc.AddChild(_folders); Body.AddChild(Stage.Group(sc));
            var add = UiSkin.Btn(I18n.T("+ Add folder"), () => _addDlg.PopupCenteredRatio(0.7f), "folder");
            Stage.ActionStyle(add, 20);
            Body.AddChild(UiSkin.Row(add));
            Body.AddChild(new HSeparator());
            Body.AddChild(Stage.Heading(I18n.T("Rocksmith songs (.psarc)"), 21, Stage.Mint));
            Body.AddChild(UiSkin.Lbl(I18n.T("Choose a folder (for example your Steam Rocksmith2014 or dlc folder): all its .psarc files are sent to the converter."), 12, Stage.Muted).With(l => l.AutowrapMode = TextServer.AutowrapMode.WordSmart));
            var steam = RocksmithCatalog.SteamDlc();
            var r = UiSkin.Row(UiSkin.Btn(I18n.T("Convert a folder…"), () => _rsDlg.PopupCenteredRatio(0.7f), "convert"));
            if (steam != "") r.AddChild(UiSkin.Btn(I18n.T("Use Steam folder"), () => ConvertFolder(steam)));
            Body.AddChild(r);
            Body.AddChild(new HSeparator());
            Body.AddChild(Stage.Heading(I18n.T("Converted songs"), 21, Stage.Mint));
            _info = UiSkin.Lbl("", 13, Stage.Paper); _info.AutowrapMode = TextServer.AutowrapMode.WordSmart; Body.AddChild(_info);
            Body.AddChild(UiSkin.Row(
                UiSkin.Btn(I18n.T("Open converted folder"), () => { DirAccess.MakeDirRecursiveAbsolute(SongCatalog.ConvDir()); OS.ShellOpen(SongCatalog.ConvDir()); }, "folder"),
                UiSkin.Btn(I18n.T("Restore hidden songs"), () => { Cfg.SetList("hidden_songs", new List<string>()); Refresh(); }),
                UiSkin.Btn(I18n.T("Rescan"), Refresh)));
            _addDlg = new FileDialog { FileMode = FileDialog.FileModeEnum.OpenDir, Access = FileDialog.AccessEnum.Filesystem, Title = I18n.T("Folder with songs (.gp3 .gp4 .gp5 .gpx .gp .rsong .psarc)") };
            _addDlg.DirSelected += p => { var d = Cfg.GetStrList("song_dirs"); if (!d.Contains(p)) { d.Add(p); Cfg.SetList("song_dirs", d); } Refresh(); };
            _rsDlg = new FileDialog { FileMode = FileDialog.FileModeEnum.OpenDir, Access = FileDialog.AccessEnum.Filesystem, Title = I18n.T("Choose a folder with .psarc files") };
            _rsDlg.DirSelected += ConvertFolder;
            AddChild(_addDlg); AddChild(_rsDlg);
        }

        void ConvertFolder(string dir)
        {
            Close();
            app.Dialogs.Conv.Open();
            app.Dialogs.Conv.AddFiles(new[] { dir });
        }

        public override void OnOpen() { Changed = false; ShowCounts(); }
        public override void OnClose() => _revision++;

        void Refresh() { Changed = true; ShowCounts(); }

        static int CountSongs(string folder, bool converted)
        {
            try
            {
                return converted
                    ? Directory.EnumerateDirectories(folder).Count(x => File.Exists(Path.Combine(x, "cancion.rsong")))
                    : Directory.EnumerateFiles(folder).Count(f => f.EndsWith(".psarc", StringComparison.OrdinalIgnoreCase)
                        || SongLoader.Supported.Contains(f.GetExtension().ToLowerInvariant()));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return -1; }
        }

        async void ShowCounts()
        {
            int revision = ++_revision;
            foreach (var c in _folders.GetChildren()) c.QueueFree();
            var dirs = Cfg.GetStrList("song_dirs");
            var labels = new List<Label>();
            if (dirs.Count == 0) _folders.AddChild(UiSkin.Lbl(I18n.T("No folders added yet."), 13, Stage.Muted));
            foreach (string dd in dirs)
            {
                var l = UiSkin.Lbl(dd + "   …", 13, Stage.Paper);
                labels.Add(l);
                l.SizeFlagsHorizontal = SizeFlags.ExpandFill; l.ClipText = true;
                _folders.AddChild(UiSkin.Row(l, UiSkin.IconBtn("trash", I18n.T("Remove from library"), () => { var x = Cfg.GetStrList("song_dirs"); x.Remove(dd); Cfg.SetList("song_dirs", x); Refresh(); }, false, 36, 30)));
            }
            string conv = SongCatalog.ConvDir();
            _info.Text = conv + "   …";
            var (counts, converted) = await Task.Run(() => (dirs.Select(d => CountSongs(d, false)).ToArray(), CountSongs(conv, true)));
            if (revision != _revision || !IsInstanceValid(this)) return;
            for (int i = 0; i < dirs.Count; i++)
            {
                labels[i].Text = $"{dirs[i]}   ({I18n.F("%d songs", Math.Max(0, counts[i]))})";
                if (counts[i] < 0) labels[i].AddThemeColorOverride("font_color", UiSkin.Red);
            }
            _info.Text = I18n.F("%d converted songs in %s", Math.Max(0, converted), conv) + "   ·   " + I18n.F("%d hidden", Cfg.GetStrList("hidden_songs").Count);
        }
    }
}
