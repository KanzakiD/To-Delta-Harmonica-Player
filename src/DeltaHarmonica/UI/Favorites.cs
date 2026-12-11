using System.Text;

namespace DeltaHarmonica.UI;

/// <summary>
/// 收藏的曲目名单，每行一个曲名。
///
/// 存到用户目录（<c>%APPDATA%\TO-Delta-Harmonica-Player\favorites.txt</c>），不放在曲谱目录：
/// 覆盖安装不会丢；刷新曲库时也不会被当成谱面文件扫进列表。
/// </summary>
public sealed class Favorites
{
    private readonly HashSet<string> _names = new(StringComparer.OrdinalIgnoreCase);

    public string FilePath { get; }

    public Favorites(string? path = null)
    {
        FilePath = path ?? DefaultPath();
        Load();
    }

    public static string DefaultPath() => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "TO-Delta-Harmonica-Player", "favorites.txt");

    public int Count => _names.Count;

    public bool Contains(string name) => _names.Contains(name);

    /// <summary>切换收藏状态，返回切换后是否为收藏。每次切换立即落盘。</summary>
    public bool Toggle(string name)
    {
        if (!_names.Remove(name))
        {
            _names.Add(name);
        }
        Save();
        return _names.Contains(name);
    }

    /// <summary>清掉已不存在的曲目，返回删除条数。曲目被删除或改名后不留脏数据。</summary>
    public int Prune(IEnumerable<string> existing)
    {
        var alive = new HashSet<string>(existing, StringComparer.OrdinalIgnoreCase);
        var dead = _names.Where(n => !alive.Contains(n)).ToList();
        foreach (var name in dead)
        {
            _names.Remove(name);
        }
        if (dead.Count > 0)
        {
            Save();
        }
        return dead.Count;
    }

    private void Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return;
            foreach (var line in File.ReadAllLines(FilePath, Encoding.UTF8))
            {
                var name = line.Trim();
                if (name.Length > 0) _names.Add(name);
            }
        }
        catch (IOException)
        {
            // 读失败按"没有收藏"处理，不影响曲库
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private void Save()
    {
        try
        {
            var dir = Path.GetDirectoryName(FilePath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var sorted = _names.OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase);
            File.WriteAllLines(FilePath, sorted, new UTF8Encoding(false));
        }
        catch (IOException)
        {
            // 写失败只影响收藏持久化，界面状态仍然正确
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
