using System.Text.Json;

namespace WageTracker.WinForms.Common;

/// <summary>
/// Remembers how the user arranged the windows: their size, the dividers inside them, and the column widths. It is kept in a
/// small file of its own rather than the database, because it belongs to the screen and not to the payroll records. Losing it only
/// brings back the usual layout, so problems with the file are ignored.
/// </summary>
internal static class SavedLayout
{
    private static Dictionary<string, double[]>? _saved;
    private static string? _file;

    /// <summary>Where the layout is kept. Until it is set, nothing is remembered.</summary>
    public static string? File
    {
        get => _file;
        set => (_file, _saved) = (value, null);
    }

    /// <returns>What was saved, or null if there is nothing or it isn't <paramref name="count"/> usable numbers.</returns>
    public static double[]? Get(string name, int count) =>
        Load().TryGetValue(name, out var values) && values?.Length == count && values.All(v => double.IsFinite(v) && v >= 0) ? values : null;

    public static void Set(string name, params double[] values)
    {
        if (_file is null)
            return;
        var saved = Load();
        saved[name] = values;
        try
        {
            if (Path.GetDirectoryName(_file) is { Length: > 0 } folder)
                Directory.CreateDirectory(folder);
            System.IO.File.WriteAllText(_file, JsonSerializer.Serialize(saved));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>Keeps the widths the user drags the grid's columns to. Call it once the columns are added.</summary>
    /// <param name="name">Names the grid in the file, so don't change it later.</param>
    public static DataGridView Remember(this DataGridView grid, string name)
    {
        float[] before = [];
        grid.MouseDown += (_, _) => before = Weights(grid);
        // The grid sets the new width while it handles the mouse button, so look once it is done.
        grid.MouseUp += (_, _) => grid.BeginInvoke(() =>
        {
            var now = Weights(grid);
            if (now.Length == before.Length && !now.SequenceEqual(before))
                Set(Key(grid, name), Array.ConvertAll(now, w => (double)w));
        });
        grid.RestoreColumns(name);
        return grid;
    }

    /// <summary>Sets the columns to their saved widths. Only needed again if the columns are replaced.</summary>
    public static void RestoreColumns(this DataGridView grid, string name)
    {
        if (Get(Key(grid, name), grid.ColumnCount) is not { } weights || weights.Any(w => w is < 0.01 or > 10_000))
            return;
        for (var i = 0; i < weights.Length; i++)
            grid.Columns[i].FillWeight = (float)weights[i];
    }

    /// <summary>The number of columns is part of the name, since a monthly pay period has four or five weeks.</summary>
    private static string Key(DataGridView grid, string name) => $"columns: {name}, {grid.ColumnCount}";

    private static float[] Weights(DataGridView grid) => grid.Columns.Cast<DataGridViewColumn>().Select(c => c.FillWeight).ToArray();

    private static Dictionary<string, double[]> Load()
    {
        if (_saved is not null)
            return _saved;
        try
        {
            if (_file is not null && System.IO.File.Exists(_file))
                _saved = JsonSerializer.Deserialize<Dictionary<string, double[]>>(System.IO.File.ReadAllText(_file));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
        }
        return _saved ??= [];
    }
}
