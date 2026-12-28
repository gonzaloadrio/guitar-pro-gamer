using System.Collections.Generic;
using System.Linq;
using Godot;

namespace GuitarProGamer
{
    /// <summary>Library management: the songs folder, Rocksmith folders to convert and hidden songs.</summary>
    public partial class LibraryManager : ModalWindow
    {
        readonly Label _info; readonly FileDialog _dirDlg, _rsDlg;
        public bool Changed { get; private set; }

        public LibraryManager(Main a) : base(a, I18n.T("Manage library"), new Vector2(800, 0))
        {
            Body.AddChild(Stage.Heading(I18n.T("Songs folder"), 21, Stage.Mint));
            Body.AddChild(UiSkin.Lbl(I18n.T("All your songs live here: examples, imported files and conversions. Opening or adding a song copies it into this folder."), 12, Stage.Muted).With(l => l.AutowrapMode = TextServer.AutowrapMode.WordSmart));
            _info = UiSkin.Lbl("", 13, Stage.Paper); _info.AutowrapMode = TextServer.AutowrapMode.WordSmart; Body.AddChild(_info);
            Body.AddChild(UiSkin.Row(
                UiSkin.Btn(I18n.T("Open folder"), () => { DirAccess.MakeDirRecursiveAbsolute(SongFolder.Dir()); OS.ShellOpen(SongFolder.Dir()); }, "folder"),
                UiSkin.Btn(I18n.T("Change folder…"), () => _dirDlg.PopupCenteredRatio(0.7f)),
                UiSkin.Btn(I18n.T("Restore hidden songs"), () => { Cfg.SetList("hidden_songs", new List<string>()); Refresh(); }),
                UiSkin.Btn(I18n.T("Rescan"), Refresh)));
            Body.AddChild(new HSeparator());
            Body.AddChild(Stage.Heading(I18n.T("Rocksmith songs (.psarc)"), 21, Stage.Mint));
            Body.AddChild(UiSkin.Lbl(I18n.T("Choose a folder (for example your Steam Rocksmith2014 or dlc folder): all its .psarc files are sent to the converter."), 12, Stage.Muted).With(l => l.AutowrapMode = TextServer.AutowrapMode.WordSmart));
            var steam = RocksmithCatalog.SteamDlc();
            var r = UiSkin.Row(UiSkin.Btn(I18n.T("Convert a folder…"), () => _rsDlg.PopupCenteredRatio(0.7f), "convert"));
            if (steam != "") r.AddChild(UiSkin.Btn(I18n.T("Use Steam folder"), () => ConvertFolder(steam)));
            Body.AddChild(r);
            _dirDlg = new FileDialog { FileMode = FileDialog.FileModeEnum.OpenDir, Access = FileDialog.AccessEnum.Filesystem, Title = I18n.T("Songs folder") };
            _dirDlg.DirSelected += p => { Cfg.Set("songs_dir", p); SongFolder.InstallExamples(); Refresh(); };
            _rsDlg = new FileDialog { FileMode = FileDialog.FileModeEnum.OpenDir, Access = FileDialog.AccessEnum.Filesystem, Title = I18n.T("Choose a folder with .psarc files") };
            _rsDlg.DirSelected += ConvertFolder;
            AddChild(_dirDlg); AddChild(_rsDlg);
        }

        void ConvertFolder(string dir)
        {
            Close();
            app.Dialogs.Conv.Open();
            app.Dialogs.Conv.AddFiles(new[] { dir });
        }

        public override void OnOpen() { Changed = false; ShowInfo(); }

        void Refresh() { Changed = true; ShowInfo(); }

        void ShowInfo() => _info.Text = SongFolder.Dir() + "   ·   " + I18n.F("%d hidden", Cfg.GetStrList("hidden_songs").Count);
    }
}
