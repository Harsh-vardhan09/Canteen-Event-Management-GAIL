namespace CanteenManagement.Client.Features.Realtime;

// App-wide signal that request state changed. Mutating handlers raise it after SaveChanges;
// interactive queue/list pages subscribe, reload, and re-render. Singleton.
public sealed class RequestChangeNotifier
{
    public event Action? Changed;

    public void NotifyChanged() => Changed?.Invoke();
}
