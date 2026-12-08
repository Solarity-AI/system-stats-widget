// SPDX-FileCopyrightText: 2026 Solarity AI LLC <https://solarityai.com>
// SPDX-License-Identifier: LicenseRef-Solarity-AI-Use
// HW Widget for Windows - "Show all processes": every program in a sortable, filterable list, and the filter it uses.
// C# 5 only. Copied from the CI widget's "Show all jobs" window (AllView.cs), with this widget's own columns.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace HwWidget
{
    // 1 program: its copies merged by name, as in the card's busiest-process lists.
    public sealed class ProcRow
    {
        public string Name = "";
        public int Copies;
        public double Cpu = double.NaN, Mem = double.NaN, Read = double.NaN, Gpu = double.NaN;   // %, bytes, bytes/s, %
    }

    // Pure merge, filter and sort, so the self-test can check them.
    public static class ProcView
    {
        public static readonly string[] Shows = { "All programs", "Using the CPU", "Using the GPU", "Reading data" };
        public static readonly string[] ShowKeys = { "", "cpu", "gpu", "read" };

        // From the per-instance counters ("chrome#1" is a 2nd copy of chrome); CPU time is per core, so divided by cores.
        public static List<ProcRow> Merge(IDictionary<string, double> cpu, IDictionary<string, double> mem, IDictionary<string, double> read, double cores)
        {
            Dictionary<string, ProcRow> by = new Dictionary<string, ProcRow>(StringComparer.OrdinalIgnoreCase);
            Add(by, mem, delegate(ProcRow r, double v) { r.Mem = (double.IsNaN(r.Mem) ? 0 : r.Mem) + v; }, true);
            Add(by, cpu, delegate(ProcRow r, double v) { r.Cpu = (double.IsNaN(r.Cpu) ? 0 : r.Cpu) + v / (cores > 0 ? cores : 1); }, false);
            Add(by, read, delegate(ProcRow r, double v) { r.Read = (double.IsNaN(r.Read) ? 0 : r.Read) + v; }, false);
            List<ProcRow> list = new List<ProcRow>(by.Values);
            foreach (ProcRow r in list) if (!double.IsNaN(r.Cpu)) r.Cpu = Math.Min(100, r.Cpu);
            return list;
        }

        static void Add(Dictionary<string, ProcRow> by, IDictionary<string, double> values, Action<ProcRow, double> put, bool counts)
        {
            if (values == null) return;
            foreach (KeyValuePair<string, double> kv in values)
            {
                if (double.IsNaN(kv.Value) || double.IsInfinity(kv.Value)) continue;
                string n = TopList.BaseName(kv.Key);
                if (n.Length == 0 || n.Equals("_Total", StringComparison.OrdinalIgnoreCase) || n.Equals("Idle", StringComparison.OrdinalIgnoreCase)) continue;
                ProcRow r;
                if (!by.TryGetValue(n, out r)) { r = new ProcRow(); r.Name = n; by[n] = r; }
                if (counts) r.Copies++;
                put(r, Math.Max(0, kv.Value));
            }
        }

        // search: every word must appear in the name (case-insensitive). show: "", "cpu", "gpu" or "read".
        // sort: cpu, memory, gpu, read (biggest first) or name; ties by name, so the order never flickers.
        public static List<ProcRow> Apply(List<ProcRow> rows, string search, string show, string sort)
        {
            string[] words = (search ?? "").Trim().ToLowerInvariant().Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            List<ProcRow> list = new List<ProcRow>();
            foreach (ProcRow r in rows)
            {
                if (show == "cpu" && !(r.Cpu >= 0.5)) continue;
                if (show == "gpu" && !(r.Gpu >= 0.5)) continue;
                if (show == "read" && !(r.Read >= 1024)) continue;
                string hay = r.Name.ToLowerInvariant();
                bool all = true;
                foreach (string w in words) if (hay.IndexOf(w, StringComparison.Ordinal) < 0) { all = false; break; }
                if (all) list.Add(r);
            }
            Func<ProcRow, double> key;
            switch (sort)
            {
                case "memory": key = delegate(ProcRow r) { return r.Mem; }; break;
                case "gpu": key = delegate(ProcRow r) { return r.Gpu; }; break;
                case "read": key = delegate(ProcRow r) { return r.Read; }; break;
                case "name": key = null; break;
                default: key = delegate(ProcRow r) { return r.Cpu; }; break;
            }
            list.Sort(delegate(ProcRow a, ProcRow b)
            {
                if (key != null)
                {
                    double x = key(a), y = key(b);
                    x = double.IsNaN(x) ? -1 : x; y = double.IsNaN(y) ? -1 : y;
                    int c = y.CompareTo(x);
                    if (c != 0) return c;
                }
                return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });
            return list;
        }

        // The list's 1 grey row when nothing shows: why, and the way out ("" = rows are shown).
        public static string EmptyText(int shown, int total, string search, string show)
        {
            if (shown > 0) return "";
            if (total == 0) return "Reading programs…";
            string why = (search ?? "").Trim().Length > 0 ? "No program matches \"" + search.Trim() + "\"" : "No program is " + ShowWords(show) + " right now";
            return why + " · double-click here to clear the filters";
        }

        static string ShowWords(string show)
        {
            return show == "cpu" ? "using the CPU" : show == "gpu" ? "using the GPU" : show == "read" ? "reading data" : "running";
        }

        public static string Count(int shown, int total)
        {
            return shown.ToString("N0", CultureInfo.InvariantCulture) + " of " + total.ToString("N0", CultureInfo.InvariantCulture) + (total == 1 ? " program" : " programs");
        }
    }

    internal sealed class ProcViewForm : Form
    {
        readonly TextBox search = new TextBox();
        readonly ComboBox show = new ComboBox();
        readonly Label count = new Label();
        readonly ListView list = new ListView();
        readonly Settings settings;
        readonly Action save;
        List<ProcRow> rows = new List<ProcRow>();
        string sort;
        bool loading;

        static readonly string[] Columns = { "Program", "Copies", "CPU", "Memory", "GPU", "Data read" };
        static readonly string[] SortKeys = { "name", "", "cpu", "memory", "gpu", "read" };

        // save writes the settings; the self-test passes one that writes nothing.
        public ProcViewForm(Settings s, Action save)
        {
            settings = s; this.save = save;
            sort = Array.IndexOf(SortKeys, s.ViewSort) >= 0 && s.ViewSort.Length > 0 ? s.ViewSort : "cpu";
            Text = "HW Widget: all programs";
            Font = new Font("Segoe UI", 9f);
            StartPosition = FormStartPosition.CenterScreen;
            Size = new Size(760, 600);
            MinimumSize = new Size(520, 320);
            ShowInTaskbar = true;

            FlowLayoutPanel bar = new FlowLayoutPanel();
            bar.Dock = DockStyle.Top; bar.Height = 40; bar.Padding = new Padding(8, 8, 8, 4); bar.WrapContents = false;
            Label sl = new Label(); sl.Text = "Search"; sl.AutoSize = true; sl.Margin = new Padding(0, 6, 4, 0);
            search.Width = 220; search.Text = s.ViewSearch;
            search.AccessibleName = "Search programs";
            Label tl = new Label(); tl.Text = "Show"; tl.AutoSize = true; tl.Margin = new Padding(12, 6, 4, 0);
            show.DropDownStyle = ComboBoxStyle.DropDownList; show.Width = 140; show.AccessibleName = "Show filter";
            show.Items.AddRange(ProcView.Shows);
            count.AutoSize = true; count.Margin = new Padding(16, 6, 0, 0);
            bar.Controls.AddRange(new Control[] { sl, search, tl, show, count });

            list.Dock = DockStyle.Fill; list.View = View.Details; list.FullRowSelect = true; list.HideSelection = false;
            list.AccessibleName = "Programs";
            typeof(Control).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(list, true, null);   // no flicker at each refresh
            for (int i = 0; i < Columns.Length; i++)
            {
                ColumnHeader h = list.Columns.Add(Columns[i], i == 0 ? 240 : i == 1 ? 70 : 95);
                if (i > 0) h.TextAlign = HorizontalAlignment.Right;
            }
            list.ColumnClick += delegate(object o, ColumnClickEventArgs e) { if (SortKeys[e.Column].Length > 0) { sort = SortKeys[e.Column]; Save(); Fill(); } };

            Label hint = new Label();
            hint.Dock = DockStyle.Bottom; hint.Height = 24; hint.Padding = new Padding(8, 4, 8, 0);
            hint.Text = "Copies of a program count as 1 row. Click a column title to sort.";
            hint.ForeColor = SystemColors.GrayText;

            Controls.Add(list); Controls.Add(bar); Controls.Add(hint);

            loading = true;
            int si = Array.IndexOf(ProcView.ShowKeys, s.ViewShow);
            show.SelectedIndex = si < 0 ? 0 : si;
            loading = false;
            // Search filters at once; the setting is written once typing pauses, not on every key.
            saveSoon.Interval = 600; saveSoon.Tick += delegate { saveSoon.Stop(); Save(); };
            search.TextChanged += delegate { if (loading) return; saveSoon.Stop(); saveSoon.Start(); Fill(); };
            FormClosed += delegate { if (saveSoon.Enabled) { saveSoon.Stop(); Save(); } saveSoon.Dispose(); };
            show.SelectedIndexChanged += delegate { if (!loading) { Save(); Fill(); } };
            // The empty row's way out: the search and the Show filter back to all programs.
            list.ItemActivate += delegate
            {
                if (list.SelectedItems.Count == 0 || (list.SelectedItems[0].Tag as string) != ClearTag) return;
                loading = true; search.Text = ""; show.SelectedIndex = 0; loading = false;
                Save(); Fill();
            };
        }

        const string ClearTag = "clear";

        readonly Timer saveSoon = new Timer();

        string ShowKey { get { return show.SelectedIndex > 0 ? ProcView.ShowKeys[show.SelectedIndex] : ""; } }
        public string SortKey { get { return sort; } }

        void Save()
        {
            if (loading) return;
            settings.ViewSearch = search.Text; settings.ViewShow = ShowKey; settings.ViewSort = sort;
            if (save != null) save();
        }

        // Called with every reading while the window is open; null = not read yet.
        public void SetData(List<ProcRow> r)
        {
            rows = r ?? new List<ProcRow>();
            Fill();
        }

        // A settings file edited by hand (live reload) moves the controls too, without saving them again.
        public void ApplySettings()
        {
            loading = true;
            if (search.Text != settings.ViewSearch) search.Text = settings.ViewSearch;
            int si = Array.IndexOf(ProcView.ShowKeys, settings.ViewShow);
            show.SelectedIndex = si < 0 ? 0 : si;
            if (Array.IndexOf(SortKeys, settings.ViewSort) >= 0 && settings.ViewSort.Length > 0) sort = settings.ViewSort;
            loading = false;
            Fill();
        }

        // The selected program and the first visible one, by name: kept across a refill, so a refresh never loses the user's place.
        public string SelectedName { get { return list.SelectedItems.Count > 0 ? list.SelectedItems[0].Tag as string : null; } }
        public void SelectName(string name) { foreach (ListViewItem it in list.Items) it.Selected = name != null && (it.Tag as string) == name; }
        public int RowCount { get { return list.Items.Count - (emptyRow ? 1 : 0); } }   // programs only, never the empty-list row
        bool emptyRow;
        public string CountText { get { return count.Text; } }

        void Fill()
        {
            List<ProcRow> shown = ProcView.Apply(rows, search.Text, ShowKey, sort);
            string sel = SelectedName;
            string topName = list.Items.Count > 0 && list.TopItem != null ? list.TopItem.Tag as string : null;
            list.BeginUpdate();
            list.Items.Clear();
            ListViewItem top = null;
            foreach (ProcRow r in shown)
            {
                ListViewItem it = new ListViewItem(new string[] {
                    r.Name, r.Copies.ToString(CultureInfo.InvariantCulture), Cell(r.Cpu, Fmt.Pct), Cell(r.Mem, Fmt.Bytes), Cell(r.Gpu, Fmt.Pct), Cell(r.Read, Fmt.Rate) });
                it.Tag = r.Name;
                list.Items.Add(it);
                if (sel != null && r.Name == sel) { it.Selected = true; it.Focused = true; }
                if (topName != null && r.Name == topName) top = it;
            }
            string empty = ProcView.EmptyText(shown.Count, rows.Count, search.Text, ShowKey);
            emptyRow = empty.Length > 0;
            if (emptyRow)
            {
                ListViewItem e = new ListViewItem(empty); e.Tag = rows.Count > 0 ? ClearTag : null; e.ForeColor = SystemColors.GrayText;
                list.Items.Add(e);
            }
            list.EndUpdate();
            if (top != null) try { list.TopItem = top; } catch (Exception) { top.EnsureVisible(); }
            else if (list.SelectedItems.Count > 0) list.SelectedItems[0].EnsureVisible();
            count.Text = ProcView.Count(shown.Count, rows.Count);
        }

        static string Cell(double v, Func<double, string> fmt) { return double.IsNaN(v) ? "" : fmt(v); }
    }
}
