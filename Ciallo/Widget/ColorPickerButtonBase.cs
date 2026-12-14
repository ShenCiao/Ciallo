using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Primitives.PopupPositioning;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Ciallo.Data;
using Ciallo.Editor;
using Ciallo.GuiControl;
using Frent;
using R3;

namespace Ciallo.Widget;

public abstract class ColorPickerButtonBase : Button
{
    public static readonly StyledProperty<Entity> PaletteDocumentProperty =
        AvaloniaProperty.Register<ColorPickerButtonBase, Entity>(nameof(PaletteDocument));
    public Entity PaletteDocument
    {
        get => GetValue(PaletteDocumentProperty);
        set => SetValue(PaletteDocumentProperty, value);
    }
    public bool Deferred { get; set; }
    public bool EditAlpha { get; set; } = true;
    private readonly ColorSample _sample = new();
    private Entity _document;
    private IDisposable? _documentChanges,
        _swatches;
    private ColorPicker? _editor;
    private Flyout? _popup;
    private bool _releasing;
    private protected abstract Vector4? SelectedColor { get; }
    private protected abstract void SetEdited(Vector4 color);
    private protected virtual void ConfigureEditor(ColorPicker editor) { }
    private protected virtual void SyncEditor(ColorPicker editor)
    {
        editor.Color = SelectedColor ?? Vector4.One;
    }

    protected ColorPickerButtonBase()
    {
        Click += (_, _) => OpenEditor();
        Content = _sample;
        ClickMode = ClickMode.Release;
    }

    private protected void Sync()
    {
        _sample.Show(SelectedColor);
        if (_editor != null) SyncEditor(_editor);
    }

    protected override void OnAttachedToLogicalTree(LogicalTreeAttachmentEventArgs e)
    {
        base.OnAttachedToLogicalTree(e);
        Sync();
        FollowDocument();
    }

    protected override void OnDetachedFromLogicalTree(LogicalTreeAttachmentEventArgs e)
    {
        CloseEditor();
        _documentChanges?.Dispose();
        _swatches?.Dispose();
        base.OnDetachedFromLogicalTree(e);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == PaletteDocumentProperty && ((ILogical)this).IsAttachedToLogicalTree)
            FollowDocument();
    }

    internal void CloseEditor()
    {
        _editor?.InvalidateOwner();
        _releasing = true;
        _popup?.Hide();
        _releasing = false;
    }

    private void FollowDocument()
    {
        _documentChanges?.Dispose();
        if (PaletteDocument.IsNull)
            _documentChanges = AppDocumentManager.WorkingDocument.Subscribe(BindDocument);
        else
            BindDocument(PaletteDocument);
    }

    private void BindDocument(Entity document)
    {
        _swatches?.Dispose();
        if (_document != document)
        {
            CloseEditor();
            _editor?.Swatches.ResetDocument();
        }
        _document = document;
        if (_editor != null)
            _swatches = DocumentColorControls.BindSwatches(_editor.Swatches, document);
    }

    private void OpenEditor()
    {
        if (_popup?.IsOpen == true)
        {
            _popup.Hide();
            return;
        }
        if (_editor == null)
        {
            _editor = new();
            ConfigureEditor(_editor);
            _editor.Edited += SetEdited;
            _popup = new Flyout
            {
                Content = _editor, Placement = PlacementMode.Bottom,
                PlacementConstraintAdjustment = PopupPositionerConstraintAdjustment.FlipY |
                    PopupPositionerConstraintAdjustment.SlideX | PopupPositionerConstraintAdjustment.SlideY |
                    PopupPositionerConstraintAdjustment.ResizeX | PopupPositionerConstraintAdjustment.ResizeY,
            };
            _popup.FlyoutPresenterClasses.Add("colorPicker");
            _editor.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Escape)
                {
                    _editor.RestoreOriginal();
                    _popup.Hide();
                    e.Handled = true;
                }
            };
            _popup.Closing += (_, e) => e.Cancel = !_releasing && _editor.ModalOperation;
            _popup.Opened += (_, _) => _editor.FocusText();
            _swatches = DocumentColorControls.BindSwatches(_editor.Swatches, _document);
        }
        _editor.EditAlpha = EditAlpha;
        _editor.Deferred = Deferred;
        SyncEditor(_editor);
        _editor.Begin(SelectedColor ?? Vector4.One);
        if (!_document.IsNull)
            _editor.Swatches.Palette = _document.Get<ColorManager>().Swatches.Value;
        _popup!.ShowAt(this);
    }
}
