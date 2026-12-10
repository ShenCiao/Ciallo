using Ciallo.Localization;
using System.ComponentModel;
using System.Numerics;
using Ciallo.Command;
using Ciallo.Data;
using Frent;
using ObservableCollections;
using R3;

namespace Ciallo.GuiControl;

// These editors follow the document's working brush; none of their values are tool preferences.
internal sealed class DocumentBrushOptions : INotifyPropertyChanged, IDisposable
{
    private readonly CompositeDisposable _bindings = new(),
        _material = new();
    private readonly BindableReactiveProperty<Entity> _working;
    private readonly BindableReactiveProperty<Vector4> _documentColor;
    public Entity Document { get; }
    public CommandManager History { get; }
    public BrushManager Brushes { get; }
    public bool Stroke { get; }
    public string Title => Localizer.Current[Stroke ? "Stroke brush" : "Fill brush"];
    public IReadOnlyList<BrushChoice> Choices { get; }
    public event PropertyChangedEventHandler? PropertyChanged;

    public DocumentBrushOptions(Entity document, bool stroke)
    {
        Document = document;
        Stroke = stroke;
        History = document.Get<CommandManager>();
        Brushes = document.Get<BrushManager>();
        _documentColor = document.Get<ColorManager>().CurrentColor;
        var selection = document.Get<SelectionManager>();
        _working = stroke ? selection.WorkingStrokeBrush : selection.WorkingFillBrush;
        var palette = stroke ? Brushes.StrokeBrushes : Brushes.FillBrushes;
        var view = palette
            .CreateView(b => new BrushChoice(
                document,
                b,
                stroke ? b.Get<StrokeBrushSetting>().Name : b.Get<FillBrushSetting>().Name
            ))
            .AddTo(_bindings);
        Choices = view.ToNotifyCollectionChanged().AddTo(_bindings);
        Watch(_documentColor, nameof(MixedColor), _bindings);
        _working.Subscribe(BindMaterial).AddTo(_bindings);
    }

    public BrushChoice? Selected
    {
        get => Choices.FirstOrDefault(c => c.Brush == _working.Value);
        set
        {
            if (value != null)
                _working.Value = value.Brush;
        }
    }

    private void BindMaterial(Entity brush)
    {
        _material.Clear();
        if (!brush.IsNull && Stroke)
        {
            var s = brush.Get<StrokeBrushSetting>();
            s.IndependentRadius.Select(radius => radius.HasValue).DistinctUntilChanged().Skip(1)
                .Subscribe(_ => PropertyChanged?.Invoke(this, new(nameof(BrushWithRadius)))).AddTo(_material);
            Watch(s.Color, nameof(MixedColor), _material);
            Watch(s.ActiveBrushFlags, null, _material);
        }
        PropertyChanged?.Invoke(this, new(null));
    }

    private void Watch<T>(ReactiveProperty<T> value, string? name, CompositeDisposable lifetime) =>
        value.Skip(1).Subscribe(_ => PropertyChanged?.Invoke(this, new(name))).AddTo(lifetime);

    public FillBrushSetting? FillBrush => !Stroke && !_working.Value.IsNull ? _working.Value.Get<FillBrushSetting>() : null;

    public StrokeBrushSetting? BrushWithRadius =>
        StrokeBrush is { IndependentRadius.Value: not null } brush
            ? brush : null;

    private StrokeBrushSetting? StrokeBrush => Stroke && !_working.Value.IsNull ? _working.Value.Get<StrokeBrushSetting>() : null;

    // A single picker can bind straight to one field unless RGB and alpha have different owners.
    public BindableReactiveProperty<Vector4>? WholeColor
    {
        get
        {
            if (StrokeBrush is not { } brush) return _documentColor;
            const BrushFlags both = BrushFlags.UseShapeRgb | BrushFlags.UseShapeAlpha;
            return (brush.ActiveBrushFlags.Value & both) switch { both => _documentColor, 0 => brush.Color, _ => null };
        }
    }

    public Vector4 MixedColor
    {
        get => StrokeBrush?.ResolveColor(_documentColor.Value) ?? _documentColor.Value;
        set
        {
            if (value == MixedColor) return;
            var brush = StrokeBrush!;
            bool documentRgb = brush.ActiveBrushFlags.Value.HasFlag(BrushFlags.UseShapeRgb);
            var rgb = documentRgb ? _documentColor : brush.Color;
            var alpha = documentRgb ? brush.Color : _documentColor;
            CommandBuffer.Begin(History, "Set brush color")
                .Set(rgb, value.WithAlpha(rgb.Value.W))
                .Set(alpha, alpha.Value.WithAlpha(value.W))
                .Commit(CommitPolicy.Coalesce(brush.Color));
        }
    }

    public void Dispose()
    {
        _material.Dispose();
        _bindings.Dispose();
    }
}
