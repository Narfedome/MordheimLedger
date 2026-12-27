using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace MordheimLedgerApp.Services;

public class LoadingService : INotifyPropertyChanged
{
    private static int _loadingCount;

    private int _depth;
    private bool _isLoading;

    /// <summary>Un chargement est en cours dans l'appli, quel que soit l'écran (chacun a son instance).</summary>
    public static bool IsAnyLoading => _loadingCount > 0;

    public bool IsLoading
    {
        get => _isLoading;
        private set
        {
            if (_isLoading == value) return;
            _isLoading = value;
            _loadingCount += value ? 1 : -1;
            OnPropertyChanged();
        }
    }

    public async Task RunAsync(Func<Task> action)
    {
        Show();
        try { await action(); }
        finally { Hide(); }
    }

    public void Show()
    {
        if (++_depth == 1) IsLoading = true;
    }

    public void Hide()
    {
        if (--_depth <= 0) { _depth = 0; IsLoading = false; }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
