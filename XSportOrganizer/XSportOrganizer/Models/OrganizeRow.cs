using System.ComponentModel;
using System.Runtime.CompilerServices;
using XSportOrganizer.Core;

namespace XSportOrganizer.Models;

public sealed class OrganizeRow : INotifyPropertyChanged
{
    private SportCategory? _category;
    private SportLeague _league = SportLeague.General;
    private string _preview = "";

    public required string SourcePath { get; init; }
    public required string FileName { get; init; }
    public required string SizeLabel { get; init; }
    public required string CleanTitle { get; init; }

    public SportCategory? Category
    {
        get => _category;
        set
        {
            if (_category == value) return;
            _category = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CategoryLabel));
        }
    }

    public SportLeague League
    {
        get => _league;
        set
        {
            if (_league == value) return;
            _league = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(LeagueLabel));
        }
    }

    public string CategoryLabel => Category is { } c ? SportContract.CategoryLabel(c) : "—";
    public string LeagueLabel => SportContract.LeagueLabel(League);

    public string Preview
    {
        get => _preview;
        set
        {
            if (_preview == value) return;
            _preview = value;
            OnPropertyChanged();
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public void RefreshPreview()
    {
        if (Category is not { } category)
        {
            Preview = "Assign a category";
            return;
        }
        Preview = SportPaths.PreviewRelativePath(FileName, category, League);
    }

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
