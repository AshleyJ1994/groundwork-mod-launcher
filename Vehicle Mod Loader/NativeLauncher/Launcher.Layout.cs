using System;
using System.Drawing;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Windows.Forms;

namespace GroundworkLauncher {
    internal sealed partial class Launcher {
        readonly Label[] summaryValues = new Label[4];
        TextBox search;
        ChoiceButton libraryFilter, launchTarget;
        Label resultCount, emptyLibrary, sessionHint;
        ListBox sessionPackages;
        Button viewImage;

        static TableLayoutPanel Stack(params SizeType[] rows) {
            var panel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = rows.Length,
                Margin = Padding.Empty };
            foreach (var row in rows)
                panel.RowStyles.Add(new RowStyle(row, row == SizeType.Percent ? 100 : 0));
            return panel;
        }

        static FlowLayoutPanel Inline() {
            return new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = false, Margin = Padding.Empty };
        }

        void Build() {
            var root = Stack(SizeType.Absolute, SizeType.Percent, SizeType.Absolute);
            root.RowStyles[0].Height = 64;
            root.RowStyles[2].Height = 34;
            Controls.Add(root);

            var header = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1,
                Margin = Padding.Empty, Padding = new Padding(20, 0, 13, 0), BackColor = Sidebar };
            header.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var brand = Inline();
            brand.Anchor = AnchorStyles.Left;
            var mark = new Panel { Size = new Size(36, 34), BackColor = Gold, Margin = new Padding(0, 0, 12, 0) };
            mark.Paint += delegate(object sender, PaintEventArgs e) {
                using (var line = new Pen(BaseColor, 2.5f)) {
                    e.Graphics.DrawLines(line, new[] {new Point(6, 22), new Point(13, 12),
                        new Point(19, 17), new Point(28, 8), new Point(30, 10)});
                    e.Graphics.DrawLine(line, 6, 26, 30, 26);
                }
            };
            var brandText = TextLabel("Groundwork Mod Launcher", 14, Ink, FontStyle.Bold);
            brandText.Margin = new Padding(0, 4, 0, 0);
            brand.Controls.Add(mark);
            brand.Controls.Add(brandText);
            header.Controls.Add(brand, 0, 0);

            var actions = Inline();
            actions.Anchor = AnchorStyles.Right;
            openMods = Action("Open Mods folder");
            openMods.Click += delegate {
                try { Process.Start("explorer.exe", "\"" + store.EnsureModsFolder(settings) + "\""); }
                catch (Exception error) { footer.Text = error.Message; }
            };
            refreshMods = Action("Refresh");
            refreshMods.Click += async delegate { await RefreshLibrary(false); };
            import = Action("Import mods", true);
            import.Click += async delegate { await ImportMods(); };
            actions.Controls.AddRange(new Control[] {openMods, refreshMods, import});
            header.Controls.Add(actions, 1, 0);
            root.Controls.Add(header, 0, 0);

            var body = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Margin = Padding.Empty };
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 184));
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 334));
            root.Controls.Add(body, 0, 1);

            var rail = Stack(SizeType.AutoSize, SizeType.Percent, SizeType.AutoSize);
            rail.BackColor = Sidebar;
            rail.Padding = new Padding(12, 17, 12, 12);
            var railTitle = TextLabel("Categories", 10, Fade, FontStyle.Bold);
            railTitle.Margin = new Padding(8, 0, 0, 12);
            rail.Controls.Add(railTitle, 0, 0);
            var navList = Stack(Enumerable.Repeat(SizeType.Absolute, Store.Categories.Length + 1).ToArray());
            navList.Dock = DockStyle.Top;
            navList.Height = 39 * (Store.Categories.Length + 1);
            foreach (string entry in new[] {"All mods", "Vehicles", "Maps", "Items", "Production Facilities", "Prefabs", "Scripts / Tools"}) {
                string value = entry;
                var nav = Action(entry);
                nav.AutoSize = false;
                nav.Dock = DockStyle.Fill;
                nav.TextAlign = ContentAlignment.MiddleLeft;
                nav.Padding = new Padding(8, 0, 0, 0);
                nav.Margin = new Padding(0, 0, 0, 3);
                nav.FlatAppearance.MouseOverBackColor = Line;
                nav.Click += delegate { ShowCategory(value); };
                navList.RowStyles[navigation.Count].Height = 39;
                navList.Controls.Add(nav, 0, navigation.Count);
                navigation[value] = nav;
            }
            rail.Controls.Add(navList, 0, 1);
            configure = Action("Launcher settings");
            configure.Dock = DockStyle.Fill;
            configure.Margin = Padding.Empty;
            configure.Click += delegate { OpenSettings(); };
            rail.Controls.Add(configure, 0, 2);
            body.Controls.Add(rail, 0, 0);

            var library = Stack(SizeType.AutoSize, SizeType.AutoSize, SizeType.Absolute, SizeType.AutoSize, SizeType.Percent);
            library.Padding = new Padding(22, 18, 20, 14);
            library.RowStyles[2].Height = 48;
            var heading = Stack(SizeType.AutoSize, SizeType.AutoSize);
            heading.AutoSize = true;
            heading.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            title = TextLabel("", 23, Ink, FontStyle.Bold);
            subtitle = TextLabel("", 9.5f, Fade);
            subtitle.Dock = DockStyle.Fill;
            subtitle.AutoSize = false;
            subtitle.AutoEllipsis = true;
            subtitle.Height = 23;
            subtitle.Margin = new Padding(0, 4, 0, 12);
            heading.Controls.Add(title, 0, 0);
            heading.Controls.Add(subtitle, 0, 1);
            library.Controls.Add(heading, 0, 0);
            var summary = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 4, RowCount = 1,
                Margin = new Padding(0, 0, 0, 12), BackColor = Line };
            var summaryLabels = new[] {"Installed", "Enabled", "Disabled", "Tools / stored"};
            for (int index = 0; index < summaryLabels.Length; index++) {
                summary.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
                var cell = Stack(SizeType.AutoSize, SizeType.AutoSize);
                cell.AutoSize = true;
                cell.BackColor = PanelColor;
                cell.Margin = new Padding(0, 0, index == summaryLabels.Length - 1 ? 0 : 1, 0);
                cell.Padding = new Padding(10, 7, 6, 8);
                var value = TextLabel("0", 17, index == 1 ? Green : Ink, FontStyle.Bold);
                value.AccessibleName = summaryLabels[index] + " package count";
                summaryValues[index] = value;
                cell.Controls.Add(value, 0, 0);
                var caption = TextLabel(summaryLabels[index], 8.5f, Fade);
                caption.AutoEllipsis = true;
                caption.Dock = DockStyle.Fill;
                caption.AutoSize = false;
                caption.Height = 18;
                cell.Controls.Add(caption, 0, 1);
                summary.Controls.Add(cell, index, 0);
            }
            library.Controls.Add(summary, 0, 1);

            var filters = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1,
                Margin = Padding.Empty, Padding = new Padding(0, 4, 0, 4) };
            filters.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            filters.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            filters.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 143));
            var searchPanel = new Panel { BackColor = PanelColor, Dock = DockStyle.Fill,
                Margin = new Padding(0, 4, 10, 4) };
            var searchLabel = new Label { Text = "Search", Dock = DockStyle.Left, Width = 58,
                ForeColor = Fade, Padding = new Padding(9, 0, 0, 0),
                TextAlign = ContentAlignment.MiddleLeft };
            var searchArea = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 8, 8, 0) };
            search = new TextBox { BorderStyle = BorderStyle.None, BackColor = PanelColor, ForeColor = Ink,
                Dock = DockStyle.Top, Margin = Padding.Empty, AccessibleName = "Search mod packages" };
            search.TextChanged += delegate { RefreshRows(); };
            searchLabel.Click += delegate { search.Focus(); };
            search.KeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.KeyCode == Keys.Escape && search.Text.Length > 0) { search.Clear(); e.SuppressKeyPress = true; }
                if (e.KeyCode == Keys.Down && grid.Rows.Count > 0) { grid.Focus(); e.SuppressKeyPress = true; }
            };
            searchArea.Controls.Add(search);
            searchPanel.Controls.Add(searchArea);
            searchPanel.Controls.Add(searchLabel);
            filters.Controls.Add(searchPanel, 0, 0);
            libraryFilter = Selector("Filter by library status", "All statuses", "Enabled", "Disabled", "On demand / stored");
            libraryFilter.Margin = new Padding(0, 5, 0, 0);
            libraryFilter.SelectedIndexChanged += delegate { RefreshRows(); };
            filters.Controls.Add(libraryFilter, 1, 0);
            library.Controls.Add(filters, 0, 2);

            resultCount = TextLabel("", 9, Fade);
            resultCount.Margin = new Padding(0, 0, 0, 8);
            library.Controls.Add(resultCount, 0, 3);
            var librarySurface = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty, BackColor = PanelColor };
            BuildGrid();
            emptyLibrary = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = Fade, BackColor = PanelColor, AccessibleName = "Empty mod library message" };
            librarySurface.Controls.Add(emptyLibrary);
            librarySurface.Controls.Add(grid);
            library.Controls.Add(librarySurface, 0, 4);
            body.Controls.Add(library, 1, 0);

            var right = Stack(SizeType.Percent, SizeType.Absolute);
            right.RowStyles[1].Height = 226;
            right.Padding = new Padding(0, 17, 14, 14);
            var details = Stack(SizeType.AutoSize, SizeType.Absolute, SizeType.AutoSize, SizeType.AutoSize, SizeType.AutoSize,
                SizeType.AutoSize);
            details.AutoScroll = true;
            details.BackColor = PanelColor;
            details.Margin = new Padding(0, 0, 0, 10);
            details.Padding = new Padding(13, 12, 13, 11);
            detailKind = TextLabel("", 9, Fade, FontStyle.Bold);
            detailKind.Margin = new Padding(0, 0, 0, 7);
            details.Controls.Add(detailKind, 0, 0);
            preview = new CoverImage { Dock = DockStyle.Fill,
                BackColor = BaseColor, Margin = new Padding(0, 0, 0, 7), Cursor = Cursors.Hand };
            preview.Click += delegate { ShowModImage(); };
            details.Controls.Add(preview, 0, 1);
            detailTitle = TextLabel("", 16, Ink, FontStyle.Bold);
            detailTitle.MaximumSize = new Size(283, 0);
            details.Controls.Add(detailTitle, 0, 2);
            detailStatus = TextLabel("", 9, Green, FontStyle.Bold);
            detailStatus.Margin = new Padding(0, 4, 0, 5);
            details.Controls.Add(detailStatus, 0, 3);
            detailBody = TextLabel("", 9, Fade);
            detailBody.MaximumSize = new Size(262, 0);
            detailBody.Margin = new Padding(0, 0, 0, 7);
            details.Controls.Add(detailBody, 0, 4);
            var detailActions = Inline();
            toggle = Action("Enable"); toggle.Click += delegate { Toggle(); };
            tool = Action("Show file"); tool.Click += delegate { OpenSelected(); };
            viewImage = Action("Full image");
            viewImage.Click += delegate { ShowModImage(); };
            foreach (var action in new[] {toggle, tool, viewImage}) {
                action.Padding = new Padding(8, 0, 8, 0);
                action.Margin = new Padding(0, 0, 6, 0);
            }
            detailActions.Controls.AddRange(new Control[] {toggle, tool, viewImage});
            details.Controls.Add(detailActions, 0, 5);
            right.Controls.Add(details, 0, 0);
            ClientSizeChanged += delegate { if (preview.Image != null) UpdateImage(Selected); };
            BuildSession(right);
            body.Controls.Add(right, 2, 0);

            var statusBar = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1,
                BackColor = Sidebar, Padding = new Padding(15, 1, 8, 1), Margin = Padding.Empty };
            statusBar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            statusBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            statusBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            footer = new Label { Dock = DockStyle.Fill, ForeColor = Fade, AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft, Margin = Padding.Empty };
            issuesButton = Action("Folder issues");
            issuesButton.Anchor = AnchorStyles.Right;
            issuesButton.Visible = false;
            issuesButton.Click += delegate { ShowMessages("Mods folder issues", issues); };
            statusBar.Controls.Add(footer, 0, 0);
            statusBar.Controls.Add(issuesButton, 1, 0);
            root.Controls.Add(statusBar, 0, 2);
        }

        sealed class ChoiceButton : Button {
            readonly string[] options;
            int selected;
            public event EventHandler SelectedIndexChanged;
            public int SelectedIndex {
                get { return selected; }
                set {
                    if (selected == value) return;
                    selected = value;
                    Text = options[value];
                    AccessibleDescription = Text;
                    if (SelectedIndexChanged != null) SelectedIndexChanged(this, EventArgs.Empty);
                }
            }
            public ChoiceButton(string name, string[] choices) {
                options = choices;
                Text = options[0];
                AccessibleDescription = Text;
                AccessibleName = name;
                Dock = DockStyle.Top;
                Height = 32;
                Margin = Padding.Empty;
                Padding = new Padding(9, 0, 27, 0);
                FlatStyle = FlatStyle.Flat;
                FlatAppearance.BorderSize = 0;
                FlatAppearance.MouseOverBackColor = Selection;
                BackColor = Line;
                ForeColor = Ink;
                TextAlign = ContentAlignment.MiddleLeft;
            }
            protected override void OnPaint(PaintEventArgs e) {
                base.OnPaint(e);
                int x = ClientSize.Width - 17, y = ClientSize.Height / 2;
                using (var pen = new Pen(Enabled ? Ink : Fade, 1.5f))
                    e.Graphics.DrawLines(pen, new[] {new Point(x - 4, y - 2), new Point(x, y + 2), new Point(x + 4, y - 2)});
            }
            protected override void OnClick(EventArgs e) {
                base.OnClick(e);
                var menu = new ContextMenuStrip { BackColor = PanelColor, ForeColor = Ink, ShowImageMargin = false };
                for (int i = 0; i < options.Length; i++) {
                    int value = i;
                    var item = menu.Items.Add(options[i]);
                    item.ForeColor = value == selected ? Gold : Ink;
                    item.Click += delegate { SelectedIndex = value; };
                }
                menu.Closed += delegate { menu.Dispose(); };
                menu.Show(this, new Point(0, Height));
            }
            protected override bool ProcessCmdKey(ref Message message, Keys keyData) {
                if (keyData == Keys.Down || keyData == (Keys.Alt | Keys.Down)) {
                    OnClick(EventArgs.Empty);
                    return true;
                }
                return base.ProcessCmdKey(ref message, keyData);
            }
        }

        static ChoiceButton Selector(string name, params string[] options) {
            return new ChoiceButton(name, options);
        }

        sealed class CoverImage : PictureBox {
            public bool Fit { get; set; }
            protected override void OnPaint(PaintEventArgs e) {
                if (Image == null || Width <= 0 || Height <= 0) return;
                if (Fit) {
                    float fit = Math.Min((Width - 20f) / Image.Width, (Height - 14f) / Image.Height);
                    var target = new RectangleF((Width - Image.Width * fit) / 2, (Height - Image.Height * fit) / 2,
                        Image.Width * fit, Image.Height * fit);
                    e.Graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    e.Graphics.DrawImage(Image, target);
                    return;
                }
                float scale = Math.Max((float)Width / Image.Width, (float)Height / Image.Height);
                float width = Width / scale, height = Height / scale;
                e.Graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                e.Graphics.DrawImage(Image, new Rectangle(0, 0, Width, Height),
                    new RectangleF((Image.Width - width) / 2, (Image.Height - height) / 2, width, height), GraphicsUnit.Pixel);
            }
        }

        void BuildGrid() {
            grid = new DataGridView { Dock = DockStyle.Fill, BackgroundColor = PanelColor, BorderStyle = BorderStyle.None,
                GridColor = Line, CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
                EnableHeadersVisualStyles = false, ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None,
                AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false, ReadOnly = true,
                RowHeadersVisible = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = false,
                Margin = Padding.Empty, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                AccessibleName = "Mod packages" };
            grid.RowTemplate.Height = 44;
            grid.ColumnHeadersHeight = 36;
            grid.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle { BackColor = Sidebar, ForeColor = Fade,
                SelectionBackColor = Sidebar, SelectionForeColor = Fade,
                Font = new Font("Segoe UI Semibold", 9f), Padding = new Padding(9, 0, 0, 0) };
            grid.DefaultCellStyle = new DataGridViewCellStyle { BackColor = PanelColor, ForeColor = Ink,
                SelectionBackColor = Selection, SelectionForeColor = Ink, Padding = new Padding(9, 0, 3, 0) };
            grid.Columns.Add(new DataGridViewCheckBoxColumn {
                Name = "enabled", HeaderText = "", Width = 39, AutoSizeMode = DataGridViewAutoSizeColumnMode.None,
                ThreeState = true, ToolTipText = "Enable or disable the package. Space toggles the selected row."
            });
            grid.Columns.Add("name", "Package");
            grid.Columns.Add("category", "Category");
            grid.Columns.Add("status", "Status");
            grid.Columns["name"].FillWeight = 48;
            grid.Columns["category"].FillWeight = 31;
            grid.Columns["status"].FillWeight = 21;
            foreach (DataGridViewColumn column in grid.Columns)
                column.SortMode = DataGridViewColumnSortMode.NotSortable;
            grid.CurrentCellChanged += delegate { if (!refreshing) ShowDetail(); };
            grid.CellPainting += PaintPackageCheck;
            grid.CellClick += delegate(object sender, DataGridViewCellEventArgs e) {
                if (e.RowIndex >= 0 && e.ColumnIndex == grid.Columns["enabled"].Index)
                    Toggle(grid.Rows[e.RowIndex].Tag as Mod);
            };
            grid.KeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.KeyCode == Keys.Space) { Toggle(); e.SuppressKeyPress = true; }
            };
        }

        void PaintPackageCheck(object sender, DataGridViewCellPaintingEventArgs e) {
            if (e.RowIndex < 0 || e.ColumnIndex != grid.Columns["enabled"].Index) return;
            e.Paint(e.CellBounds, DataGridViewPaintParts.Background | DataGridViewPaintParts.SelectionBackground |
                DataGridViewPaintParts.Border | DataGridViewPaintParts.Focus);
            e.Handled = true;
            var mod = grid.Rows[e.RowIndex].Tag as Mod;
            if (mod == null || !InGame(mod)) return;
            int size = (int)Math.Round(15 * e.Graphics.DpiX / 96);
            int x = e.CellBounds.Left + (e.CellBounds.Width - size) / 2;
            int y = e.CellBounds.Top + (e.CellBounds.Height - size) / 2;
            var bounds = new Rectangle(x, y, size, size);
            if (!mod.Enabled) {
                using (var outline = new Pen(Fade, 1.3f)) e.Graphics.DrawRectangle(outline, bounds);
                return;
            }
            using (var fill = new SolidBrush(Gold)) e.Graphics.FillRectangle(fill, bounds);
            using (var check = new Pen(BaseColor, 1.9f))
                e.Graphics.DrawLines(check, new[] {new Point(x + size / 5, y + size / 2),
                    new Point(x + 2 * size / 5, y + 7 * size / 10), new Point(x + 4 * size / 5, y + size / 3)});
        }

        void BuildSession(TableLayoutPanel right) {
            var plan = Stack(SizeType.AutoSize, SizeType.AutoSize, SizeType.AutoSize, SizeType.Percent, SizeType.AutoSize);
            plan.BackColor = PanelColor;
            plan.Padding = new Padding(13, 12, 13, 11);
            var headingRow = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2,
                RowCount = 1, Margin = new Padding(0, 0, 0, 5) };
            headingRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            headingRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var heading = TextLabel("Next session", 13, Ink, FontStyle.Bold);
            heading.Anchor = AnchorStyles.Left;
            session = Action("Review mods");
            session.Margin = Padding.Empty;
            session.Padding = new Padding(8, 0, 8, 0);
            session.Click += delegate { ReviewSession(); };
            headingRow.Controls.Add(heading, 0, 0);
            headingRow.Controls.Add(session, 1, 0);
            plan.Controls.Add(headingRow, 0, 0);
            launchTarget = Selector("Game session type", "Vehicle / stock game", "Map game");
            launchTarget.SelectedIndexChanged += delegate { ShowDetail(); };
            plan.Controls.Add(launchTarget, 0, 1);
            sessionHint = TextLabel("", 9, Fade);
            sessionHint.MaximumSize = new Size(280, 0);
            sessionHint.Margin = new Padding(0, 6, 0, 5);
            plan.Controls.Add(sessionHint, 0, 2);
            sessionPackages = new ListBox { BackColor = BaseColor, ForeColor = Ink, BorderStyle = BorderStyle.None,
                IntegralHeight = false, HorizontalScrollbar = true, Dock = DockStyle.Fill, Margin = Padding.Empty,
                AccessibleName = "Packages selected for next session" };
            plan.Controls.Add(sessionPackages, 0, 3);
            launch = Action("Launch game", true);
            launch.Dock = DockStyle.Fill;
            launch.Margin = new Padding(0, 8, 0, 0);
            launch.MinimumSize = new Size(0, 42);
            launch.Click += async delegate { await Launch(); };
            plan.Controls.Add(launch, 0, 4);
            right.Controls.Add(plan, 0, 1);
        }

        void ReviewSession() {
            if (!MapMode) { ShowVehicleSession(); return; }
            try {
                bool legacy, withVehicles, cancelled;
                string difficulty;
                PickMap(settings.Mods.Where(m => m.Enabled && m.Category == "Maps").ToList(),
                    settings.Mods.Where(m => m.Enabled && !String.IsNullOrEmpty(m.MapTarget)).ToList(),
                    SessionVehicles(), out legacy, out withVehicles, out difficulty, out cancelled, true);
            } catch (Exception error) { ShowMessages("Could not inspect session", new[] {error.Message}); }
        }

        protected override bool ProcessCmdKey(ref Message message, Keys keyData) {
            if (keyData == (Keys.Control | Keys.F)) {
                search.Focus();
                search.SelectAll();
                return true;
            }
            return base.ProcessCmdKey(ref message, keyData);
        }

        void UpdateImage(Mod mod) {
            string key = mod == null ? "" : mod.Id + "|" + mod.File + "|" + mod.LastWriteUtcTicks;
            if (!String.Equals(preview.Tag as string, key, StringComparison.Ordinal)) {
                var old = preview.Image;
                bool fit = false;
                preview.Image = mod == null ? null : LoadModImage(mod, out fit);
                preview.Fit = fit;
                if (old != null) old.Dispose();
                preview.Tag = key;
            }
            bool hasImage = preview.Image != null;
            var details = (TableLayoutPanel)preview.Parent;
            details.RowStyles[1].Height = hasImage ? Math.Max(98, Math.Min(154, 105 + (ClientSize.Height - 651) / 2)) : 0;
            if (hasImage) preview.Invalidate();
            preview.Visible = viewImage.Visible = hasImage;
            preview.AccessibleName = mod == null ? "Mod preview" : mod.Name + " preview";
        }

        static Image LoadModImage(Mod mod, out bool fit) {
            fit = true;
            try {
                if ((mod.Category == "Maps" || Path.GetExtension(mod.File).Equals(".gwsvehicle",
                        StringComparison.OrdinalIgnoreCase)) && File.Exists(mod.File)) {
                    using (var archive = ZipFile.OpenRead(mod.File)) {
                        var entry = archive.GetEntry("thumbnail.png");
                        if (entry != null && entry.Length >= 24 && entry.Length <= 2000000) {
                            using (var input = new BinaryReader(entry.Open())) {
                                var bytes = input.ReadBytes((int)entry.Length);
                                if (bytes.Length == entry.Length &&
                                    bytes[0] == 137 && bytes[1] == 80 && bytes[2] == 78 && bytes[3] == 71 &&
                                    bytes[12] == 'I' && bytes[13] == 'H' && bytes[14] == 'D' && bytes[15] == 'R' &&
                                    PreviewDimension(bytes, 16) > 0 && PreviewDimension(bytes, 16) <= 2048 &&
                                    PreviewDimension(bytes, 20) > 0 && PreviewDimension(bytes, 20) <= 2048) {
                                    using (var buffer = new MemoryStream(bytes, false)) return DetachedImage(buffer);
                                }
                            }
                        }
                    }
                }
            } catch (IOException) { }
            catch (InvalidDataException) { }
            catch (UnauthorizedAccessException) { }
            catch (ArgumentException) { }

            var shop = EmbeddedImage("DealerPreview.", mod.Id);
            if (shop != null) return shop;
            fit = false;
            return EmbeddedImage("ModPreview.", mod.Id);
        }

        static Image EmbeddedImage(string prefix, string modId) {
            using (var stream = typeof(Launcher).Assembly.GetManifestResourceStream(prefix + modId))
                return stream == null ? null : DetachedImage(stream);
        }

        static uint PreviewDimension(byte[] header, int offset) {
            return ((uint)header[offset] << 24) | ((uint)header[offset + 1] << 16) |
                ((uint)header[offset + 2] << 8) | header[offset + 3];
        }

        static Image DetachedImage(Stream stream) {
            using (var image = Image.FromStream(stream, false, true)) return new Bitmap(image);
        }

        void ShowModImage() {
            if (preview.Image == null || Selected == null) return;
            var work = Screen.FromControl(this).WorkingArea;
            using (var screenshot = preview.Fit ? EmbeddedImage("ModPreview.", Selected.Id) : null)
            using (var dialog = new Form { Text = Selected.Name, StartPosition = FormStartPosition.CenterParent,
                BackColor = BaseColor, ClientSize = new Size(Math.Min(1080, work.Width - 80), Math.Min(720, work.Height - 100)),
                MinimizeBox = false, KeyPreview = true }) {
                var image = new PictureBox { Image = preview.Image, Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom,
                    AccessibleName = Selected.Name + " image" };
                dialog.KeyDown += delegate(object sender, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) dialog.Close(); };
                dialog.Controls.Add(image);
                if (screenshot != null) {
                    var swap = Action("Show in-game screenshot");
                    swap.Dock = DockStyle.Bottom;
                    swap.Click += delegate {
                        bool showingShop = ReferenceEquals(image.Image, preview.Image);
                        image.Image = showingShop ? screenshot : preview.Image;
                        swap.Text = showingShop ? "Show shop image" : "Show in-game screenshot";
                    };
                    dialog.Controls.Add(swap);
                    swap.BringToFront();
                }
                dialog.ShowDialog(this);
                image.Image = null;
            }
        }
    }
}
