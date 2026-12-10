using System.Numerics;
using Tmds.DBus.Protocol;

namespace Ciallo.Widget;

internal static class PortalColorSampler
{
    // PickColor is asynchronous: subscribe before sending the request so a quick
    // selection/cancel cannot arrive between the method reply and the subscription.
    internal static async Task<Vector4?> Pick(string parent)
    {
        const string service = "org.freedesktop.portal.Desktop",
            desktop = "/org/freedesktop/portal/desktop";
        using var bus = new DBusConnection(
            DBusAddress.Session ?? throw new IOException("No desktop session bus.")
        );
        await bus.ConnectAsync();
        var token = "ciallo_" + Guid.NewGuid().ToString("N");
        var request = $"{desktop}/request/{bus.UniqueName![1..].Replace('.', '_')}/{token}";
        var result = new TaskCompletionSource<Vector4?>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        using var watch = await bus.WatchSignalAsync<Vector4?>(
            service,
            request,
            "org.freedesktop.portal.Request",
            "Response",
            (message, _) =>
            {
                var reader = message.GetBodyReader();
                if (reader.ReadUInt32() != 0)
                    return null;
                var c = reader.ReadDictionaryOfStringToVariantValue()["color"];
                return new(
                    (float)c.GetItem(0).GetDouble(),
                    (float)c.GetItem(1).GetDouble(),
                    (float)c.GetItem(2).GetDouble(),
                    1
                );
            },
            n =>
            {
                if (n.HasValue)
                    result.TrySetResult(n.Value);
                else
                    result.TrySetException(n.Exception!);
            },
            flags: ObserverFlags.EmitOnConnectionClosed | ObserverFlags.EmitOnReaderFailed
        );
        MessageBuffer message;
        using (var w = bus.GetMessageWriter())
        {
            w.WriteMethodCallHeader(
                destination: service,
                path: desktop,
                @interface: "org.freedesktop.portal.Screenshot",
                member: "PickColor",
                signature: "sa{sv}"
            );
            w.WriteString(parent);
            w.WriteDictionary(new Dictionary<string, VariantValue> { { "handle_token", token } });
            message = w.CreateMessage();
        }
        await bus.CallMethodAsync(message);
        return await result.Task;
    }
}
