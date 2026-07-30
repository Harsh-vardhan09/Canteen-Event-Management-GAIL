namespace CanteenManagement.Client.Components.Layout;

// Presentational only: sidebar drawer open/closed and collapsed/expanded state,
// shared between MainLayout and NavMenu via DI. No auth/business logic.
public class SidebarState
{
    public bool IsOpen { get; private set; }
    public bool IsCollapsed { get; private set; }

    public event Action? OnChange;

    public void ToggleOpen()
    {
        IsOpen = !IsOpen;
        OnChange?.Invoke();
    }

    public void Close()
    {
        if (!IsOpen) return;
        IsOpen = false;
        OnChange?.Invoke();
    }

    public void ToggleCollapsed()
    {
        IsCollapsed = !IsCollapsed;
        OnChange?.Invoke();
    }
}
