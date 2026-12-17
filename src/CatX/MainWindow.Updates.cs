using System.Diagnostics;
using System.IO;
using System.Windows;
using CatX.Services;

namespace CatX;

public partial class MainWindow
{
    private CatUpdate? _offer;
    private CancellationTokenSource? _updateToken;
    private bool _downloading;

    private async void Update_Click(object sender, RoutedEventArgs e)
    {
        if (_updateToken != null) { _updateToken.Cancel(); return; }
        await CheckUpdatesAsync(true);
    }

    private async Task CheckUpdatesAsync(bool manual)
    {
        if (_updateToken != null || _keyboardGuard.IsActive || _reviewOnly) return;
        using var cancel = new CancellationTokenSource(TimeSpan.FromMinutes(10));
        _updateToken = cancel;
        var token = cancel.Token;
        var label = $"CatX {CatUpdate.Current.ToString(3)}";
        string? path = null;
        try
        {
            if (_offer == null)
            {
                UpdateButton.Content = "Cancel check";
                UpdateStatus.Text = "Checking GitHub…";
                _offer = await CatUpdate.CheckAsync(token);
                UpdateStatus.Text = _offer == null
                    ? manual ? $"{label} is up to date" : label
                    : $"{label}  •  Update available";
                return;
            }

            var offer = _offer;
            _downloading = true;
            if (System.Windows.MessageBox.Show(this,
                $"Download CatX {offer.Version} ({offer.Size / 1048576d:F1} MB) and close CatX to run Windows Setup? Portable users can install a separate copy or get the ZIP from GitHub.",
                "Update CatX", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;

            UpdateButton.Content = "Cancel download";
            UpdateStatus.Text = "Starting download…";
            path = Path.Combine(Path.GetTempPath(), $"CatX-{Guid.NewGuid():N}.exe");
            await offer.DownloadAsync(path, new Progress<int>(n =>
            {
                if (_updateToken == cancel) UpdateStatus.Text = $"Downloading {offer.Version} • {n}%";
            }), token);
            UpdateStatus.Text = "Checking file and publisher…";
            UpdateButton.Content = "Cancel";
            using var file = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            await Task.Run(() => offer.Verify(file), token);
            token.ThrowIfCancellationRequested();
            if (_keyboardGuard.IsActive) return;
            using var setup = Process.Start(new ProcessStartInfo(path) { UseShellExecute = false })
                ?? throw new IOException();
            path = null;
            Close();
        }
        catch (Exception ex)
        {
            UpdateStatus.Text = cancel.IsCancellationRequested ? "Update cancelled"
                : !manual ? label
                : ex is InvalidDataException ? "Update verification failed"
                : _downloading ? "Update failed. Try again." : "Could not check GitHub. Try again.";
            _offer = null;
        }
        finally
        {
            _downloading = false;
            _updateToken = null;
            UpdateButton.Content = _offer == null ? "Check for updates" : $"Install {_offer.Version}";
            if (path != null)
            {
                try { File.Delete(path); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }
}
