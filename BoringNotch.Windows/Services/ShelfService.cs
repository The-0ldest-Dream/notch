using System;
using System.Collections.ObjectModel;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace BoringNotch;

public sealed class ShelfItem
{
    public string Path { get; }
    public string Name { get; }
    public bool IsDirectory { get; }
    public ImageSource? Icon { get; }
    public Visibility IconVisibility => Icon != null ? Visibility.Visible : Visibility.Collapsed;
    public Visibility FallbackVisibility => Icon == null ? Visibility.Visible : Visibility.Collapsed;
    public string FallbackGlyph => IsDirectory ? "\uE8B7" : "\uE8A5";

    public ShelfItem(string path)
    {
        Path = path;
        IsDirectory = Directory.Exists(path);
        Name = System.IO.Path.GetFileName(path.TrimEnd('\\', '/'));
        if (string.IsNullOrEmpty(Name)) Name = path;
        Icon = LoadIcon(path, IsDirectory);
    }

    private static ImageSource? LoadIcon(string path, bool isDirectory)
    {
        try
        {
            if (!isDirectory)
            {
                var ext = System.IO.Path.GetExtension(path).ToLowerInvariant();
                if (ext is ".png" or ".jpg" or ".jpeg" or ".bmp" or ".gif" or ".webp" or ".tif" or ".tiff")
                {
                    var bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.DecodePixelWidth = 96;
                    bmp.UriSource = new Uri(path);
                    bmp.EndInit();
                    bmp.Freeze();
                    return bmp;
                }

                using var icon = System.Drawing.Icon.ExtractAssociatedIcon(path);
                if (icon != null)
                {
                    var src = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                    src.Freeze();
                    return src;
                }
            }
        }
        catch
        {
            // fall through to the glyph fallback
        }
        return null;
    }
}

/// <summary>Files parked on the notch. Items point at the original files (nothing is copied).</summary>
public sealed class ShelfService
{
    private static string FilePath => System.IO.Path.Combine(Logger.Folder, "shelf.json");

    public ObservableCollection<ShelfItem> Items { get; } = new();

    public ShelfService()
    {
        try
        {
            if (!File.Exists(FilePath)) return;
            var paths = JsonSerializer.Deserialize<List<string>>(File.ReadAllText(FilePath)) ?? new List<string>();
            foreach (var p in paths.Where(p => File.Exists(p) || Directory.Exists(p)))
                Items.Add(new ShelfItem(p));
        }
        catch (Exception ex)
        {
            Logger.Log(ex, "Loading shelf");
        }
    }

    public void Add(IEnumerable<string> paths)
    {
        foreach (var p in paths)
        {
            if (string.IsNullOrWhiteSpace(p)) continue;
            if (!File.Exists(p) && !Directory.Exists(p)) continue;
            if (Items.Any(i => string.Equals(i.Path, p, StringComparison.OrdinalIgnoreCase))) continue;
            Items.Add(new ShelfItem(p));
        }
        Save();
    }

    public void Remove(ShelfItem item)
    {
        Items.Remove(item);
        Save();
    }

    public void Clear()
    {
        Items.Clear();
        Save();
    }

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(Logger.Folder);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(Items.Select(i => i.Path).ToList()));
        }
        catch (Exception ex)
        {
            Logger.Log(ex, "Saving shelf");
        }
    }
}
