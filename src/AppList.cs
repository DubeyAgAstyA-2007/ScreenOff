// The list control for the apps and games that turn the screen off when they start (select, add, enable, delete).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

public class AppItem
{
    public string Path;
    public bool Enabled = true;
}

public class AppList : Control
{
    private readonly float _scale;
    private readonly List<AppItem> _items = new List<AppItem>();
    private readonly SortedSet<int> _selected = new SortedSet<int>();
    private readonly Dictionary<string, Bitmap> _iconCache = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);
    private Bitmap _fallbackIcon;
    private readonly Font _nameFont;
    private readonly Font _pathFont;
    private readonly Font _footerFont;
    private readonly ContextMenuStrip _menu;

    private bool _expanded;
    private int _anchor = -1;
    private int _focus = -1;
    private int _hoverRow = -1;
    private int _hoverDelete = -1;
    private bool _hoverFooter;

    private bool _dragging;
    private bool _dragMoved;
    private int _dragStartRow = -1;
    private int _dragLastRow = -1;
    private bool _dragCtrl;
    private HashSet<int> _dragBaseSelection;

    public Func<string, bool> Confirm;
    public event EventHandler Changed;

    public AppList(float scale)
    {
        _scale = scale > 0f ? scale : 1f;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        TabStop = true;
        AccessibleRole = AccessibleRole.List;
        AccessibleName = "Apps and games";

        _nameFont = new Font("Segoe UI", 10f);
        _pathFont = new Font("Segoe UI", 8.5f);
        _footerFont = new Font("Segoe UI", 9f);
        _menu = new ContextMenuStrip();

        UpdateHeight();
        UpdateAccessibility();
    }

    public List<AppItem> Items
    {
        get { return new List<AppItem>(_items); }
    }

    public bool Expanded
    {
        get { return _expanded; }
        set
        {
            if (_expanded == value) return;
            _expanded = value;
            _hoverRow = -1;
            _hoverDelete = -1;
            _hoverFooter = false;
            UpdateHeight();
            Invalidate();
        }
    }

    public int[] Selected
    {
        get
        {
            int[] result = new int[_selected.Count];
            _selected.CopyTo(result);
            return result;
        }
    }

    public void SetItems(IEnumerable<AppItem> items)
    {
        _items.Clear();
        if (items != null)
        {
            foreach (AppItem item in items)
            {
                if (item != null) _items.Add(item);
            }
        }
        _selected.Clear();
        _anchor = -1;
        _focus = -1;
        _hoverRow = -1;
        _hoverDelete = -1;
        _hoverFooter = false;
        UpdateHeight();
        UpdateAccessibility();
        Invalidate();
    }

    public void Add(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        for (int i = 0; i < _items.Count; i++)
        {
            if (string.Equals(_items[i].Path, path, StringComparison.OrdinalIgnoreCase)) return;
        }
        _items.Add(new AppItem { Path = path, Enabled = true });
        UpdateHeight();
        UpdateAccessibility();
        Invalidate();
        OnChanged();
    }

    public void Select(int index, bool ctrl, bool shift)
    {
        if (index < 0 || index >= _items.Count) return;

        if (shift)
        {
            if (_anchor < 0 || _anchor >= _items.Count) _anchor = index;
            if (!ctrl) _selected.Clear();
            int start = Math.Min(_anchor, index);
            int end = Math.Max(_anchor, index);
            for (int i = start; i <= end; i++) _selected.Add(i);
            _focus = index;
        }
        else if (ctrl)
        {
            if (!_selected.Remove(index)) _selected.Add(index);
            _anchor = index;
            _focus = index;
        }
        else
        {
            _selected.Clear();
            _selected.Add(index);
            _anchor = index;
            _focus = index;
        }

        UpdateAccessibility();
        Invalidate();
    }

    public void SelectAll()
    {
        _selected.Clear();
        for (int i = 0; i < _items.Count; i++) _selected.Add(i);
        if (_items.Count > 0 && (_focus < 0 || _focus >= _items.Count))
        {
            _focus = 0;
            _anchor = 0;
        }
        UpdateAccessibility();
        Invalidate();
    }

    public void SetEnabled(bool on)
    {
        if (_selected.Count == 0) return;
        foreach (int idx in _selected)
        {
            if (idx >= 0 && idx < _items.Count) _items[idx].Enabled = on;
        }
        UpdateAccessibility();
        Invalidate();
        OnChanged();
    }

    public void DeleteSelected()
    {
        if (_selected.Count == 0) return;
        if (_selected.Count > 1 && Confirm != null)
        {
            if (!Confirm("Delete " + _selected.Count + " apps from the list?")) return;
        }

        int[] toRemove = Selected;
        for (int i = toRemove.Length - 1; i >= 0; i--)
        {
            int idx = toRemove[i];
            if (idx >= 0 && idx < _items.Count) _items.RemoveAt(idx);
        }
        _selected.Clear();
        ClampIndicesAfterDelete();
        UpdateHeight();
        UpdateAccessibility();
        Invalidate();
        OnChanged();
    }

    public void Delete(int index)
    {
        if (index < 0 || index >= _items.Count) return;
        _items.RemoveAt(index);

        // Shift remaining selected indexes down and drop any out-of-range index.
        SortedSet<int> updated = new SortedSet<int>();
        foreach (int idx in _selected)
        {
            if (idx < index) updated.Add(idx);
            else if (idx > index && idx - 1 < _items.Count) updated.Add(idx - 1);
        }
        _selected.Clear();
        foreach (int idx in updated) _selected.Add(idx);

        ClampIndicesAfterDelete();
        UpdateHeight();
        UpdateAccessibility();
        Invalidate();
        OnChanged();
    }

    private void ClampIndicesAfterDelete()
    {
        if (_items.Count == 0)
        {
            _focus = -1;
            _anchor = -1;
            return;
        }
        if (_focus >= _items.Count) _focus = _items.Count - 1;
        if (_anchor >= _items.Count) _anchor = _items.Count - 1;
    }

    private int S(float v)
    {
        return (int)Math.Round(v * _scale);
    }

    private int VisibleRowCount()
    {
        if (_items.Count == 0) return 0;
        return _expanded ? _items.Count : Math.Min(3, _items.Count);
    }

    private void UpdateHeight()
    {
        int rowH = S(52);
        if (_items.Count == 0)
        {
            Height = rowH;
            return;
        }
        int visible = VisibleRowCount();
        int footerH = _items.Count > 3 ? S(32) : 0;
        Height = visible * rowH + footerH;
    }

    private void UpdateAccessibility()
    {
        if (_focus < 0 || _focus >= _items.Count)
        {
            AccessibleDescription = null;
            return;
        }
        AppItem item = _items[_focus];
        string name = GetDisplayName(item.Path);
        string state = item.Enabled ? "enabled" : "disabled";
        AccessibleDescription = name + ", " + state + ", " + (_focus + 1) + " of " + _items.Count;
    }

    private static string GetDisplayName(string path)
    {
        if (string.IsNullOrEmpty(path)) return "";
        string name = Path.GetFileNameWithoutExtension(path);
        return string.IsNullOrEmpty(name) ? path : name;
    }

    private void OnChanged()
    {
        EventHandler handler = Changed;
        if (handler != null) handler(this, EventArgs.Empty);
    }

    private Rectangle GetCheckRect(int row)
    {
        int rowH = S(52);
        int size = S(18);
        return new Rectangle(S(14), row * rowH + (rowH - size) / 2, size, size);
    }

    private Rectangle GetDeleteRect(int row)
    {
        int rowH = S(52);
        int size = S(28);
        return new Rectangle(Width - S(10) - size, row * rowH + (rowH - size) / 2, size, size);
    }

    private Bitmap GetIconBitmap(string path)
    {
        if (!string.IsNullOrEmpty(path))
        {
            Bitmap cached;
            if (_iconCache.TryGetValue(path, out cached)) return cached;

            try
            {
                if (File.Exists(path))
                {
                    using (Icon ico = Icon.ExtractAssociatedIcon(path))
                    {
                        if (ico != null)
                        {
                            Bitmap bmp = ico.ToBitmap();
                            _iconCache[path] = bmp;
                            return bmp;
                        }
                    }
                }
            }
            catch
            {
                // Fall back to default application icon if extraction fails.
            }
        }

        if (_fallbackIcon == null) _fallbackIcon = SystemIcons.Application.ToBitmap();
        return _fallbackIcon;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Theme.Panel);

        int rowH = S(52);
        if (_items.Count == 0)
        {
            Rectangle emptyRect = new Rectangle(S(14), 0, Math.Max(0, Width - S(28)), rowH);
            TextRenderer.DrawText(g, "No apps yet. Click Add... to pick apps or games.", _pathFont, emptyRect, Theme.Muted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            return;
        }

        int visible = VisibleRowCount();
        int iconSize = S(24);
        int iconX = S(44);
        int textX = S(78);
        float penWidth = Math.Max(1f, 1.5f * _scale);

        for (int i = 0; i < visible; i++)
        {
            int y = i * rowH;
            AppItem item = _items[i];
            bool selected = _selected.Contains(i);

            Color rowBg = Theme.Panel;
            if (selected) rowBg = Theme.Mix(Theme.Panel, Theme.Accent, 0.22f);
            else if (_hoverRow == i) rowBg = Theme.Mix(Theme.Panel, Theme.Ink, 0.04f);

            using (SolidBrush bgBrush = new SolidBrush(rowBg))
            {
                g.FillRectangle(bgBrush, 0, y, Width, rowH);
            }

            // Checkbox
            Rectangle cb = GetCheckRect(i);
            using (GraphicsPath cbPath = Theme.Round(cb, S(4)))
            {
                if (item.Enabled)
                {
                    using (SolidBrush cbBrush = new SolidBrush(Theme.Accent))
                    {
                        g.FillPath(cbBrush, cbPath);
                    }
                    using (Pen tickPen = new Pen(Theme.OnAccent, Math.Max(1.5f, 1.8f * _scale)))
                    {
                        tickPen.StartCap = LineCap.Round;
                        tickPen.EndCap = LineCap.Round;
                        tickPen.LineJoin = LineJoin.Round;
                        PointF p1 = new PointF(cb.X + cb.Width * 0.24f, cb.Y + cb.Height * 0.52f);
                        PointF p2 = new PointF(cb.X + cb.Width * 0.44f, cb.Y + cb.Height * 0.72f);
                        PointF p3 = new PointF(cb.X + cb.Width * 0.76f, cb.Y + cb.Height * 0.30f);
                        g.DrawLines(tickPen, new PointF[] { p1, p2, p3 });
                    }
                }
                else
                {
                    using (Pen cbPen = new Pen(Theme.Muted, penWidth))
                    {
                        g.DrawPath(cbPen, cbPath);
                    }
                }
            }

            // Program icon
            Bitmap iconBmp = GetIconBitmap(item.Path);
            Rectangle iconRect = new Rectangle(iconX, y + (rowH - iconSize) / 2, iconSize, iconSize);
            if (item.Enabled)
            {
                g.DrawImage(iconBmp, iconRect);
            }
            else
            {
                ColorMatrix cm = new ColorMatrix();
                cm.Matrix33 = 0.4f;
                using (ImageAttributes ia = new ImageAttributes())
                {
                    ia.SetColorMatrix(cm);
                    g.DrawImage(iconBmp, iconRect, 0, 0, iconBmp.Width, iconBmp.Height, GraphicsUnit.Pixel, ia);
                }
            }

            // Delete button
            Rectangle del = GetDeleteRect(i);
            bool delHover = _hoverDelete == i;
            if (delHover)
            {
                using (GraphicsPath delPath = Theme.Round(del, S(4)))
                using (SolidBrush delBg = new SolidBrush(Theme.Mix(Theme.Panel, Theme.Ink, 0.08f)))
                {
                    g.FillPath(delBg, delPath);
                }
            }
            int xPad = S(8);
            using (Pen xPen = new Pen(delHover ? Theme.Bad : Theme.Muted, penWidth))
            {
                xPen.StartCap = LineCap.Round;
                xPen.EndCap = LineCap.Round;
                g.DrawLine(xPen, del.Left + xPad, del.Top + xPad, del.Right - xPad, del.Bottom - xPad);
                g.DrawLine(xPen, del.Right - xPad, del.Top + xPad, del.Left + xPad, del.Bottom - xPad);
            }

            // Name and path
            int textW = Math.Max(0, del.Left - S(8) - textX);
            Rectangle nameRect = new Rectangle(textX, y + S(8), textW, S(20));
            Rectangle pathRect = new Rectangle(textX, y + S(28), textW, S(18));

            TextRenderer.DrawText(g, GetDisplayName(item.Path), _nameFont, nameRect, item.Enabled ? Theme.Ink : Theme.Muted,
                TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            TextRenderer.DrawText(g, item.Path ?? "", _pathFont, pathRect, Theme.Muted,
                TextFormatFlags.Left | TextFormatFlags.PathEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);

            // Row divider
            if (i < visible - 1)
            {
                int divY = y + rowH - 1;
                using (Pen linePen = new Pen(Theme.Line, 1f))
                {
                    g.DrawLine(linePen, S(14), divY, Width - S(14), divY);
                }
            }

            // Focus rectangle
            if (i == _focus && Focused && ShowFocusCues)
            {
                RectangleF focusRect = new RectangleF(1.5f, y + 1.5f, Math.Max(1f, Width - 3f), Math.Max(1f, rowH - 3f));
                using (GraphicsPath focusPath = Theme.Round(focusRect, S(4)))
                using (Pen focusPen = new Pen(Theme.Ink, penWidth))
                {
                    g.DrawPath(focusPen, focusPath);
                }
            }
        }

        if (_items.Count > 3)
        {
            int footerY = visible * rowH;
            int footerH = S(32);
            string label = _expanded ? "Show fewer \u25B4" : "Show all (" + _items.Count + ") \u25BE";
            Rectangle footerRect = new Rectangle(S(14), footerY, Math.Max(0, Width - S(28)), footerH);
            TextRenderer.DrawText(g, label, _footerFont, footerRect, Theme.Lit,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }

    private int HitRow(Point pt)
    {
        int visible = VisibleRowCount();
        if (visible == 0 || pt.Y < 0) return -1;
        int row = pt.Y / S(52);
        return row < visible ? row : -1;
    }

    private bool HitFooter(Point pt)
    {
        if (_items.Count <= 3) return false;
        int top = VisibleRowCount() * S(52);
        return pt.Y >= top && pt.Y < top + S(32);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        int row = HitRow(e.Location);

        if (e.Button == MouseButtons.Left)
        {
            if (HitFooter(e.Location))
            {
                Expanded = !Expanded;
                return;
            }
            if (row < 0) return;

            if (GetCheckRect(row).Contains(e.Location))
            {
                _items[row].Enabled = !_items[row].Enabled;
                UpdateAccessibility();
                Invalidate();
                OnChanged();
                return;
            }
            if (GetDeleteRect(row).Contains(e.Location))
            {
                Delete(row);
                return;
            }

            bool ctrl = (ModifierKeys & Keys.Control) != 0;
            bool shift = (ModifierKeys & Keys.Shift) != 0;
            Select(row, ctrl, shift);
            Focus();

            _dragging = true;
            _dragMoved = false;
            _dragStartRow = row;
            _dragLastRow = row;
            _dragCtrl = ctrl;
            _dragBaseSelection = new HashSet<int>(_selected);
        }
        else if (e.Button == MouseButtons.Right)
        {
            if (row >= 0)
            {
                if (!_selected.Contains(row)) Select(row, false, false);
                Focus();
                ShowContextMenu(true, e.Location);
            }
            else
            {
                ShowContextMenu(false, e.Location);
            }
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int row = HitRow(e.Location);
        int del = (row >= 0 && GetDeleteRect(row).Contains(e.Location)) ? row : -1;
        bool footer = HitFooter(e.Location);

        if (_dragging && (e.Button & MouseButtons.Left) != 0)
        {
            int visible = VisibleRowCount();
            if (visible > 0)
            {
                int cur = Math.Max(0, Math.Min(visible - 1, e.Y / S(52)));
                if (cur != _dragLastRow || _dragMoved)
                {
                    _dragMoved = true;
                    _dragLastRow = cur;
                    _selected.Clear();
                    if (_dragCtrl && _dragBaseSelection != null)
                    {
                        foreach (int idx in _dragBaseSelection) _selected.Add(idx);
                    }
                    int start = Math.Min(_dragStartRow, cur);
                    int end = Math.Max(_dragStartRow, cur);
                    for (int i = start; i <= end; i++) _selected.Add(i);
                    _focus = cur;
                    UpdateAccessibility();
                    Invalidate();
                }
            }
        }

        if (row != _hoverRow || del != _hoverDelete || footer != _hoverFooter)
        {
            _hoverRow = row;
            _hoverDelete = del;
            _hoverFooter = footer;
            Cursor = footer ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button == MouseButtons.Left)
        {
            _dragging = false;
            _dragMoved = false;
            _dragBaseSelection = null;
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hoverRow = -1;
        _hoverDelete = -1;
        _hoverFooter = false;
        Cursor = Cursors.Default;
        Invalidate();
    }

    private void ShowContextMenu(bool onRow, Point location)
    {
        _menu.Items.Clear();
        if (onRow)
        {
            _menu.Items.Add("Enable", null, delegate { SetEnabled(true); });
            _menu.Items.Add("Disable", null, delegate { SetEnabled(false); });
            _menu.Items.Add(new ToolStripSeparator());
            string deleteLabel = _selected.Count == 1 ? "Delete" : "Delete...";
            _menu.Items.Add(deleteLabel, null, delegate { DeleteSelected(); });
            _menu.Items.Add(new ToolStripSeparator());
        }
        _menu.Items.Add("Select all", null, delegate { SelectAll(); });
        _menu.Show(this, location);
    }

    protected override bool IsInputKey(Keys keyData)
    {
        Keys key = keyData & Keys.KeyCode;
        if (key == Keys.Up || key == Keys.Down || key == Keys.Left || key == Keys.Right) return true;
        return base.IsInputKey(keyData);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        int visible = VisibleRowCount();

        if (e.KeyCode == Keys.Up || e.KeyCode == Keys.Down)
        {
            if (visible == 0) return;
            int next;
            if (_focus < 0 || _focus >= visible) next = e.KeyCode == Keys.Up ? visible - 1 : 0;
            else next = Math.Max(0, Math.Min(visible - 1, _focus + (e.KeyCode == Keys.Down ? 1 : -1)));
            Select(next, false, e.Shift);
            e.Handled = true;
        }
        else if (e.KeyCode == Keys.Space)
        {
            if (_items.Count == 0) return;
            int refIdx = (_focus >= 0 && _focus < _items.Count) ? _focus : (_selected.Count > 0 ? Selected[0] : -1);
            if (refIdx < 0) return;
            bool target = !_items[refIdx].Enabled;
            if (_selected.Count > 0)
            {
                SetEnabled(target);
            }
            else
            {
                _items[refIdx].Enabled = target;
                UpdateAccessibility();
                Invalidate();
                OnChanged();
            }
            e.Handled = true;
        }
        else if (e.KeyCode == Keys.Delete)
        {
            DeleteSelected();
            e.Handled = true;
        }
        else if (e.Control && e.KeyCode == Keys.A)
        {
            SelectAll();
            e.Handled = true;
        }
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        Invalidate();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            foreach (Bitmap bmp in _iconCache.Values) bmp.Dispose();
            _iconCache.Clear();
            if (_fallbackIcon != null)
            {
                _fallbackIcon.Dispose();
                _fallbackIcon = null;
            }
            _nameFont.Dispose();
            _pathFont.Dispose();
            _footerFont.Dispose();
            _menu.Dispose();
        }
        base.Dispose(disposing);
    }
}
