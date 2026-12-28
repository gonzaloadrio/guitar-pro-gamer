using System;
using System.Buffers.Binary;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace GuitarProGamer
{
    internal static class ConverterTest
    {
        // Minimal uncompressed package containing a single open string exercise.
        static void WriteExercise(string path)
        {
            var names = "songs/arr/test_lead.xml"u8;
            var xml = """<song><title>Test</title><ebeat time="0" measure="1"/><ebeat time="1"/><level><notes><note time="0"/></notes></level></song>"""u8;
            byte[] data = new byte[96 + names.Length + xml.Length];
            void Set(int pos, int value) => BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(pos), value);
            "PSAR"u8.CopyTo(data);
            "zlib"u8.CopyTo(data.AsSpan(8));
            Set(12, 96); Set(16, 30); Set(20, 2); Set(24, 65536);
            Set(53, names.Length); Set(58, 96);
            Set(78, 1); Set(83, xml.Length); Set(88, 96 + names.Length);
            Set(92, names.Length << 16 | xml.Length);
            names.CopyTo(data.AsSpan(96));
            xml.CopyTo(data.AsSpan(96 + names.Length));
            File.WriteAllBytes(path, data);
        }

        public static async void Run(Main app)
        {
            const int count = 10000;
            var dialog = app.Dialogs.Conv;
            var tree = app.GetTree();
            string root = Directory.CreateTempSubdirectory("gpg-queue-").FullName;
            string folder = Path.Combine(root, "dlc");
            string exercise = Path.Combine(root, "exercise.PSARC");
            void Require(bool ok, string step)
            {
                if (!ok) throw new InvalidOperationException(step);
                GD.Print($"[converter] OK {step}");
            }
            async Task Frame() => await app.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            async Task<int> Until(Func<bool> done)
            {
                for (int i = 1; i < 2000; i++) { await Frame(); if (done()) return i; }
                throw new TimeoutException("Queue did not settle");
            }

            try
            {
                string nested = Directory.CreateDirectory(Path.Combine(folder, "nested")).FullName;
                File.WriteAllText(Path.Combine(folder, "songs.psarc"), "");
                File.WriteAllText(Path.Combine(folder, "ignore.txt"), "");
                for (int i = 0; i < count; i++) File.WriteAllText(Path.Combine(nested, $"{i}.psarc"), "");
                WriteExercise(exercise);
                Cfg.Set("songs_dir", Path.Combine(root, "output"), false);
                dialog.Open();
                Button Find(string key) => dialog.FindChildren("*", "Button", true, false).OfType<Button>().First(b => b.Text.Equals(I18n.T(key), StringComparison.OrdinalIgnoreCase));
                var start = Find("▶ Convert");
                var cancel = Find("Cancel");
                var clear = Find("Clear list");
                var scroll = dialog.FindChildren("*", "ScrollContainer", true, false).OfType<ScrollContainer>().First();
                bool Summary(string text) => dialog.FindChildren("*", "Label", true, false).OfType<Label>().Any(l => l.Text.Contains(text));
                int updates = 0;
                dialog.LibraryChanged += () => updates++;
                dialog.AddFiles(new[] { folder, nested, exercise, exercise });
                int frames = await Until(() => !start.Disabled);
                Require(frames > 2 && Summary(I18n.F("%d waiting", count + 1)), $"recursive scan and duplicates across {frames} frames");
                scroll.ScrollVertical = int.MaxValue;
                await Frame(); await Frame();
                var bars = scroll.FindChildren("*", "ProgressBar", true, false).OfType<ProgressBar>().ToArray();
                Require(bars.Length is > 0 and < 12 && Summary("exercise.PSARC"), $"{bars.Length} rows for {count + 1} items, scrolled to last");
                Require(bars.Any(b => b.Size.X > 300 && b.GetGlobalRect().Intersects(scroll.GetGlobalRect())), "visible progress bars");
                start.EmitSignal(Button.SignalName.Pressed);
                await Frame();
                dialog.Close();
                await Frame();
                dialog.Open();
                frames = await Until(() => !cancel.Visible);
                Require(updates == 1 && Summary(I18n.F("%d with problems.", count)) && File.Exists(Path.Combine(dialog.OutDir, "exercise", "cancion.rsong")),
                    $"mixed batch completed across {frames} frames, single refresh");
                Require(scroll.FindChildren("*", "Button", true, false)
                    .OfType<Button>().Count(b => b.IsVisibleInTree() && b.Text == I18n.T("▶ Open")) == 1, "recycled open button");
                clear.EmitSignal(Button.SignalName.Pressed);
                await Frame();
                Require(clear.Disabled && start.Disabled && bars.All(b => !b.IsVisibleInTree()), "clear queue");
                dialog.AddFiles(new[] { folder });
                await Until(() => cancel.Visible);
                cancel.EmitSignal(Button.SignalName.Pressed);
                await Until(() => !cancel.Visible);
                Require(!Summary(I18n.F("%d waiting", count)), "cancel folder scan");
                clear.EmitSignal(Button.SignalName.Pressed);
                dialog.AddFiles(new[] { folder });
                await Until(() => !start.Disabled);
                start.EmitSignal(Button.SignalName.Pressed);
                cancel.EmitSignal(Button.SignalName.Pressed);
                await Until(() => !cancel.Visible);
                Require(updates == 1 && start.Disabled, "cancel conversion without redundant refresh");
                dialog.AddFiles(new[] { exercise });
                await Until(() => !start.Disabled);
                start.EmitSignal(Button.SignalName.Pressed);
                dialog.Close();
                await Until(() => updates == 2);
                Require(updates == 2, "short batch finishes while hidden");
                const int exercises = 2000;
                string valid = Directory.CreateDirectory(Path.Combine(root, "valid")).FullName;
                for (int i = 0; i < exercises; i++) File.Copy(exercise, Path.Combine(valid, $"exercise{i}.psarc"));
                app.ShowScreen("lib");
                await Frame(); await Frame();
                clear.EmitSignal(Button.SignalName.Pressed);
                var manager = app.Dialogs.Manager;
                manager.Open();
                var picker = manager.GetChildren().OfType<FileDialog>().Single(d => d.Title == I18n.T("Choose a folder with .psarc files"));
                picker.EmitSignal(FileDialog.SignalName.DirSelected, valid);
                Require(dialog.Visible && !manager.Visible, "manager forwards folder to converter");
                await Until(() => !start.Disabled);
                ulong begin = Time.GetTicksMsec();
                start.EmitSignal(Button.SignalName.Pressed);
                frames = await Until(() => !cancel.Visible);
                Require(updates == 3 && Summary(I18n.F("%d songs converted", exercises)),
                    $"{exercises} valid conversions in {Time.GetTicksMsec() - begin} ms across {frames} frames");
                var list = app.Lib.FindChildren("*", "Tree", true, false).OfType<Tree>().First();
                dialog.Close();
                frames = await Until(() => list.GetRoot()?.GetChildCount() >= exercises + 1);
                Require(list.GetSelected() != null, $"library populated after {frames} frames");
                await Until(() => !SongCatalog.Analyzing);
                var sort = app.Lib.FindChildren("*", "OptionButton", true, false).OfType<OptionButton>()
                    .Single(b => b.GetItemText(0) == I18n.T("Relevance / title A-Z"));
                var firstRow = list.GetRoot().GetFirstChild();
                begin = Time.GetTicksMsec();
                foreach (int key in new[] { 1, 2, 0, 11 })
                {
                    sort.Select(key);
                    sort.EmitSignal(OptionButton.SignalName.ItemSelected, key);
                }
                Require(list.GetSelected() != null && GodotObject.IsInstanceValid(firstRow) && list.GetRoot().GetFirstChild() == firstRow,
                    $"four sorts reuse rows in {Time.GetTicksMsec() - begin} ms");
                var search = app.Lib.FindChildren("*", "LineEdit", true, false).OfType<LineEdit>().First(l => l.IsVisibleInTree());
                search.Text = "absent123";
                search.EmitSignal(LineEdit.SignalName.TextChanged, search.Text);
                await Until(() => list.GetRoot().GetChildCount() == 0);
                search.Text = "test";
                search.EmitSignal(LineEdit.SignalName.TextChanged, search.Text);
                await Until(() => list.GetRoot().GetChildCount() == exercises + 1);
                Require(list.GetSelected() != null, "filter and restore large library");
                string imported = Directory.CreateDirectory(Path.Combine(root, "import", "extra")).FullName;
                File.Copy(Path.Combine(dialog.OutDir, "exercise", "cancion.rsong"), Path.Combine(imported, "cancion.rsong"));
                var add = app.Lib.GetChildren().OfType<FileDialog>().Single(d => d.Title == I18n.T("Add the songs of a folder"));
                add.EmitSignal(FileDialog.SignalName.DirSelected, Path.Combine(root, "import"));
                await Until(() => list.GetRoot().GetChildCount() == exercises + 2);
                Require(File.Exists(Path.Combine(dialog.OutDir, "extra", "cancion.rsong")), "background import into the songs folder");
                await Until(() => !SongCatalog.Analyzing);
                tree.Quit();
            }
            catch (Exception ex) { GD.PushError(ex.ToString()); tree.Quit(1); }
            finally { Directory.Delete(root, true); }
        }
    }
}
