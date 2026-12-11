using System.Security;
using Windows.Data.Xml.Dom;
using Windows.UI.Notifications;

namespace UsageCounter.App.Services;

public interface IToastSink
{
    /// <returns>True when the toast was handed to Windows.</returns>
    bool Show(string body);
}

/// <summary>
/// Plain WinRT toasts under Velopack's AUMID (spec §4.4). Never reads <c>ToastNotifier.Setting</c>
/// (it throws until the shell indexes a new shortcut); every failure is logged and swallowed.
/// </summary>
public sealed class ToastService : IToastSink
{
    public const string AppUserModelId = "velopack.UsageCounter";

    public bool Show(string body)
    {
        try
        {
            var xml = new XmlDocument();
            xml.LoadXml(
                "<toast><visual><binding template=\"ToastGeneric\">" +
                "<text>UsageCounter</text>" +
                $"<text>{SecurityElement.Escape(body)}</text>" +
                "</binding></visual></toast>");
            ToastNotificationManager.CreateToastNotifier(AppUserModelId).Show(new ToastNotification(xml));
            Log.Info($"toast shown: {body}");
            return true;
        }
        catch (Exception e)
        {
            Log.Warn($"toast failed: {e.GetType().Name}: {e.Message} (body: {body})");
            return false;
        }
    }
}
