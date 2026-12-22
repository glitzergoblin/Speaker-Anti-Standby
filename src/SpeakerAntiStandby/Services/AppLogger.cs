namespace SpeakerAntiStandby.Services;

public sealed class AppLogger
{
    private readonly string _filePath;
    private readonly object _sync = new();

    public AppLogger()
    {
        var directory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "SpeakerAntiStandby");
        Directory.CreateDirectory(directory);
        _filePath = Path.Combine(directory, "app.log");
    }

    public void Info(string message)
    {
        Write("INFO", message);
    }

    public void Error(string message, Exception? exception = null)
    {
        Write("ERROR", exception == null ? message : $"{message}: {exception}");
    }

    private void Write(string level, string message)
    {
        lock (_sync)
        {
            try
            {
                var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{level}] {message}{Environment.NewLine}";
                File.AppendAllText(_filePath, line);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }
}
