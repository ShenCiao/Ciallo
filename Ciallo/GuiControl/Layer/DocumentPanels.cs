using Ciallo.Localization;
using System.Numerics;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using Ciallo.Data;
using Frent;
using R3;

namespace Ciallo.GuiControl;

internal sealed class DocumentPanels : IDisposable
{
    internal readonly LayerActions Actions;
    internal LayerTree Layers => LayerPanel.Layers;
    internal LayerTree Tracks => Timeline.Tracks;
    internal readonly TimelinePanel Timeline;
    internal LayerPanel LayerPanel { get; }
    private readonly CompositeDisposable _bindings = new();
    private bool _queued, _structure = true, _refreshLayers = true, _disposed;

    internal DocumentPanels(Entity document, LayerPanel? layerPanel = null, TimelinePanel? timeline = null)
    {
        Actions = new(document);
        LayerPanel = layerPanel ?? new LayerPanel();
        Timeline = timeline ?? new TimelinePanel();
        LayerPanel.Bind(this, _bindings);
        Timeline.Bind(this, _bindings);
        document
            .Node()
            .ObserveMutation(true)
            .Where(m => m.Target.Has<CommonLayerSetting>())
            .Subscribe(_ => Schedule(true))
            .AddTo(_bindings);
        Actions.Selection.Solo.Subscribe(_ => Schedule()).AddTo(_bindings);
        Actions.Selection.SelectedLayers.Subscribe(_ => Schedule()).AddTo(_bindings);
        Actions.Selection.CurrentFrame.Subscribe(_ =>
        {
            Timeline.PositionPlayhead();
            Schedule(frameOnly: true);
        }).AddTo(_bindings);
        Actions.Selection.IsPlayingOrScrubbing.Skip(1).Where(active => !active)
            .Subscribe(_ => Schedule(frameOnly: true)).AddTo(_bindings);
        var t = Actions.Timeline;
        t.PlaybackStart.Subscribe(_ => Schedule()).AddTo(_bindings);
        t.PlaybackEnd.Subscribe(_ => Schedule()).AddTo(_bindings);
        Refresh();
    }


    internal static void DescribeButton(Button button, string tip)
    {
        tip = Localizer.Current[tip];
        AutomationProperties.SetName(button, tip);
        ToolTip.SetTip(button, tip);
    }

    internal void Schedule(bool structure = false, bool frameOnly = false)
    {
        if (frameOnly && Actions.Selection.IsPlayingOrScrubbing.Value)
            return;
        _structure |= structure;
        _refreshLayers |= !frameOnly;
        if (_queued || _disposed)
            return;
        _queued = true;
        Dispatcher.UIThread.Post(
            () =>
            {
                _queued = false;
                if (!_disposed)
                    Refresh();
            },
            DispatcherPriority.Render
        );
    }

    internal void Refresh()
    {
        if (_structure)
        {
            _structure = false;
            foreach (var layer in Actions.Document.LayerOrder())
                layer.Get<LayerPresentation>().Bind(this, layer);
            Layers.Reconcile();
            Tracks.Reconcile();
        }
        if (!_refreshLayers)
        {
            Tracks.UpdateArchetypeSelection();
            return;
        }
        Tracks.UpdateRows();
        Timeline.Refresh();
        _refreshLayers = false;
        Layers.UpdateRows();
        LayerPanel.Refresh();
    }

    internal static Color ColorOf(Vector4 v) =>
        Color.FromArgb(
            (byte)MathF.Round(v.W * 255),
            (byte)MathF.Round(v.X * 255),
            (byte)MathF.Round(v.Y * 255),
            (byte)MathF.Round(v.Z * 255)
        );

    public void Dispose()
    {
        _disposed = true;
        Timeline.Unbind();
        LayerPanel.Unbind();
        _bindings.Dispose();
    }
}
