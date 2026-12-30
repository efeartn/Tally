using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tally.Core.Library;
using Tally.Core.Models;

namespace Tally.App.ViewModels;

public sealed partial class MainViewModel
{
    [ObservableProperty]
    private bool _isScanningLibrary;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CommitBlockedReason))]
    [NotifyCanExecuteChangedFor(nameof(CommitChangesCommand))]
    [NotifyCanExecuteChangedFor(nameof(RequestResetStatsCommand))]
    private bool _hasScannedLibrary;

    private bool _loadingLocalHeaders;

    public Task InitializeAsync() => RefreshSteamAndLibraryCommand.ExecuteAsync(null);

    [RelayCommand]
    private async Task RefreshSteamAndLibraryAsync()
    {
        // Keyboard shortcuts can execute the command directly while a refresh is in flight.
        if (_disposed || IsScanningLibrary) return;
        IsScanningLibrary = true;
        _libraryCts?.Cancel();
        _libraryCts?.Dispose();
        _libraryCts = new CancellationTokenSource();
        var ct = _libraryCts.Token;
        _headerLoadCts?.Cancel();
        IsResolvingMetadata = false;
        _loadingLocalHeaders = false;

        SteamClientStatus status;
        try
        {
            var previous = HasScannedLibrary ? _knownMetadata : null;
            var result = await Task.Run(() =>
            {
                var client = _steamLocator.GetClientStatus();
                var metadata = previous ?? _metadataCache.Load();
                var games = client.InstallPath is { } path
                    ? _libraryScanner.Scan(new SteamInstallation(path, null, null, client.ActiveUserId), metadata, ct)
                    : [];
                ct.ThrowIfCancellationRequested();
                var items = games.Select(game => new GameItemViewModel(game)).ToList();
                return (client, metadata, games, items);
            }, ct);
            if (ct.IsCancellationRequested) return;

            // Read live UI state now, so changes made during a slow disk scan survive refresh.
            var selected = _allGames.Where(g => g.IsSelectedForIdle).Select(g => g.AppId).ToHashSet();
            _knownMetadata = result.metadata;
            _allGames.Clear();
            _gamesByAppId.Clear();
            foreach (var game in result.items)
            {
                game.IsFavorite = _favoriteAppIds.Contains(game.AppId);
                game.IsHidden = _hiddenAppIds.Contains(game.AppId);
                game.IsSelectedForIdle = !game.IsHidden && selected.Contains(game.AppId);
                _allGames.Add(game);
                _gamesByAppId.Add(game.AppId, game);
            }
            _gameModelsSnapshot = result.games;
            status = result.client;
            ApplyEnvironmentResults(status, null);
            HasScannedLibrary = true;
            UpdateLibrarySummaryText(status.IsInstalled);
            SyncIdlerSessions();
            if (LibraryFilter != LibraryFilterKind.Idling) ApplyLibraryFilter();
            if (IsQuickSwitcherOpen) UpdateQuickSwitcherResults();
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return;
        }
        catch (Exception ex)
        {
            if (ct.IsCancellationRequested) return;
            ErrorBannerText = $"Could not refresh the Steam library. {ex.Message}";
            if (!HasScannedLibrary)
            {
                SteamStatusText = "Steam unavailable";
                LibraryFilterStatusText = LibrarySummaryText = "Library scan failed";
                LibraryEmptyTitle = "Press F5 to retry";
            }
            return;
        }
        finally
        {
            if (!_disposed) IsScanningLibrary = false;
        }

        _ = PollEnvironmentAsync(includeProcessScan: true, status);
        _loadingLocalHeaders = _allGames.Count > 0;
        _ = ResolveLibraryMetadataAsync(ct);
        _ = LoadLocalHeadersAsync(ct);
    }

    private async Task ResolveLibraryMetadataAsync(CancellationToken ct)
    {
        if (_metadataResolver is null || _allGames.Count == 0 || !IsSteamConnected) return;

        IsResolvingMetadata = true;
        var models = _gameModelsSnapshot;
        var previous = _knownMetadata;
        try
        {
            // Even starting the native helper and serializing its input can block.
            var result = await Task.Run(async () =>
            {
                var ids = models.Select(g => g.AppId).ToArray();
                var resolved = await _metadataResolver.ResolveMetadataAsync(ids, ct).ConfigureAwait(false);
                ct.ThrowIfCancellationRequested();
                if (resolved.All(pair => previous.TryGetValue(pair.Key, out var old) && old == pair.Value))
                    return (Cache: previous, Games: models);

                var cache = new Dictionary<uint, SteamAppMetadata>(previous);
                foreach (var pair in resolved) cache[pair.Key] = pair.Value;
                var games = SteamLibraryScanner.MergeMetadata(models, cache);
                ct.ThrowIfCancellationRequested();
                _metadataCache.Save(cache, ct);
                return (Cache: cache, Games: games);
            }, ct);

            if (ct.IsCancellationRequested || ReferenceEquals(result.Cache, previous)) return;
            _knownMetadata = result.Cache;
            if (result.Cache.TryGetValue(SelectedGameAppId, out var selected) &&
                !string.IsNullOrWhiteSpace(selected.Name) && SelectedGameTitle.StartsWith("App ", StringComparison.Ordinal))
            {
                SelectedGameTitle = selected.Name;
            }
            if (models.SequenceEqual(result.Games)) return;

            _allGames.Clear();
            foreach (var model in result.Games)
            {
                var game = _gamesByAppId[model.AppId];
                game.UpdateFromModel(model);
                _allGames.Add(game);
            }
            _gameModelsSnapshot = result.Games;
            UpdateLibrarySummaryText(_steamInstallPath is not null);
            ApplyLibraryFilter();
            ApplyIdlerPickerFilter();
            if (IsQuickSwitcherOpen) UpdateQuickSwitcherResults();
        }
        catch (Exception)
        {
            // A missing or stopped Steam client should leave the local scan usable.
        }
        finally
        {
            if (!ct.IsCancellationRequested)
            {
                IsResolvingMetadata = false;
                PrefetchMissingHeaders();
            }
        }
    }

    private async Task LoadLocalHeadersAsync(CancellationToken ct)
    {
        if (_allGames.Count == 0) return;
        string? root = _steamInstallPath;
        // Prioritize the first screen, but keep local art available beyond the CDN limit.
        var games = FilteredGames.Take(32).Concat(_allGames).DistinctBy(g => g.AppId)
            .Select(g => (Item: g, g.Model)).ToArray();
        try
        {
            foreach (var batch in games.Chunk(32))
            {
                var paths = await Task.Run(() =>
                {
                    var found = new List<(GameItemViewModel Item, string Path)>();
                    foreach (var (item, model) in batch)
                    {
                        ct.ThrowIfCancellationRequested();
                        var path = _artworkCache.TryGetLocalHeaderPath(model.AppId, root, model.HeaderImageAsset);
                        if (path is not null) found.Add((item, path));
                    }
                    return found;
                }, ct);
                if (ct.IsCancellationRequested) return;
                foreach (var (game, path) in paths) game.HeaderImagePath = path;
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        finally
        {
            if (!ct.IsCancellationRequested)
            {
                _loadingLocalHeaders = false;
                PrefetchMissingHeaders();
            }
        }
    }

    private void PrefetchMissingHeaders()
    {
        if (_disposed || IsScanningLibrary || _loadingLocalHeaders || IsResolvingMetadata) return;

        _headerLoadCts?.Cancel();
        _headerLoadCts?.Dispose();
        _headerLoadCts = null;
        var missing = FilteredGames.Concat(FilteredIdlerPickerGames)
            .Where(g => string.IsNullOrWhiteSpace(g.HeaderImagePath))
            .DistinctBy(g => g.AppId)
            .Take(LowRamMode ? 48 : 160)
            .Select(g => (Item: g, g.Model)).ToArray();
        if (missing.Length == 0) return;

        _headerLoadCts = new CancellationTokenSource();
        var ct = _headerLoadCts.Token;
        string? root = _steamInstallPath;
        _ = DownloadAsync();

        async Task DownloadAsync()
        {
            try
            {
                var options = new ParallelOptions { MaxDegreeOfParallelism = 3, CancellationToken = ct };
                await Parallel.ForEachAsync(missing, options, async (entry, token) =>
                {
                    var model = entry.Model;
                    try
                    {
                        string? path = await _artworkCache.GetGameHeaderPathAsync(model.AppId, root,
                            model.HeaderImageAsset, model.CapsuleImageAsset, token).ConfigureAwait(false);
                        if (path is not null)
                        {
                            _dispatchToUi(() =>
                            {
                                if (!ct.IsCancellationRequested) entry.Item.HeaderImagePath = path;
                            });
                        }
                    }
                    catch (Exception) when (!token.IsCancellationRequested)
                    {
                        // One unavailable image must not stop the rest of the batch.
                    }
                }).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        }
    }

    private void UpdateLibrarySummaryText(bool hasSteamInstall)
    {
        if (!hasSteamInstall)
        {
            LibrarySummaryText = "Steam not detected — open any game by AppID";
            return;
        }

        int standardGames = 0;
        int installedCount = 0;
        foreach (var g in _allGames)
        {
            if (g.IsHidden)
            {
                continue;
            }

            if (g.IsInstalled)
            {
                installedCount++;
            }

            if (g.IsStandardGame && (g.IsInstalled || g.IsOwned))
            {
                standardGames++;
            }
        }
        LibrarySummaryText = $"{standardGames} games · {installedCount} installed";
    }

    private void ApplyLibraryFilter()
    {
        if (!HasScannedLibrary && IsScanningLibrary) return;
        string query = LibrarySearchQuery.Trim();
        var matching = new List<GameItemViewModel>(_allGames.Count);
        int visibleLibraryTotal = 0;

        foreach (var game in _allGames)
        {
            if (!game.IsHidden)
            {
                visibleLibraryTotal++;
            }

            if (LibraryFilter == LibraryFilterKind.Hidden)
            {
                if (!game.IsHidden)
                {
                    continue;
                }
            }
            else
            {
                if (game.IsHidden)
                {
                    continue;
                }

                bool matchesFilter = LibraryFilter switch
                {
                    LibraryFilterKind.Games => game.IsStandardGame && (game.IsInstalled || game.IsOwned),
                    LibraryFilterKind.Favorites => game.IsFavorite,
                    LibraryFilterKind.Installed => game.IsInstalled,
                    LibraryFilterKind.Idling => game.IsIdling,
                    _ => true,
                };

                if (!matchesFilter)
                {
                    continue;
                }
            }

            if (!string.IsNullOrEmpty(query) &&
                !game.Name.Contains(query, StringComparison.OrdinalIgnoreCase) &&
                !game.AppIdBadge.Contains(query, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            matching.Add(game);
        }

        bool pinFavoritesFirst = LibraryFilter != LibraryFilterKind.Hidden;
        IEnumerable<GameItemViewModel> ordered = (LibrarySort, pinFavoritesFirst) switch
        {
            (LibrarySortKind.Name, true) => matching
                .OrderByDescending(g => g.IsFavorite)
                .ThenBy(g => g.Name.StartsWith("App ", StringComparison.Ordinal))
                .ThenBy(g => g.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(g => g.AppId),
            (LibrarySortKind.Name, false) => matching
                .OrderBy(g => g.Name.StartsWith("App ", StringComparison.Ordinal))
                .ThenBy(g => g.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(g => g.AppId),
            (LibrarySortKind.Playtime, true) => matching
                .OrderByDescending(g => g.IsFavorite)
                .ThenByDescending(g => g.Model.PlaytimeMinutes)
                .ThenByDescending(g => g.IsInstalled)
                .ThenBy(g => g.Name, StringComparer.OrdinalIgnoreCase),
            (LibrarySortKind.Playtime, false) => matching
                .OrderByDescending(g => g.Model.PlaytimeMinutes)
                .ThenByDescending(g => g.IsInstalled)
                .ThenBy(g => g.Name, StringComparer.OrdinalIgnoreCase),
            (_, true) => matching.OrderByDescending(g => g.IsFavorite),
            _ => matching,
        };

        FilteredGames.ReplaceAll(ordered);

        if (string.IsNullOrEmpty(query) && LibraryFilter == LibraryFilterKind.Games)
        {
            LibraryFilterStatusText = LibrarySummaryText;
        }
        else
        {
            LibraryFilterStatusText = LibraryFilter == LibraryFilterKind.Hidden
                ? Plural(FilteredGames.Count, "hidden app", "hidden apps")
                : $"Showing {FilteredGames.Count} of {Plural(visibleLibraryTotal, "game", "games")}";
        }

        IsHiddenFilterEmpty = LibraryFilter == LibraryFilterKind.Hidden && FilteredGames.Count == 0;
        (LibraryEmptyTitle, LibraryEmptySubtitle) = LibraryFilter switch
        {
            LibraryFilterKind.Hidden => (
                "No hidden apps",
                "Right-click a game and choose Hide App to move it here."),
            LibraryFilterKind.Favorites => (
                "No pinned favorites yet",
                "Click ★ on any game or right-click to pin favorites to the top of Games and Idler."),
            _ => (
                "No matching games found",
                "Adjust your search/filter or enter any Steam AppID in the top bar."),
        };

        RebuildGameRows();

        PrefetchMissingHeaders();
    }

    private void ApplyIdlerPickerFilter()
    {
        string query = IdlerPickerSearchQuery.Trim();
        var matching = new List<GameItemViewModel>(_allGames.Count);
        int total = 0;

        foreach (var game in _allGames)
        {
            if (game.IsHidden)
            {
                continue;
            }

            total++;
            bool matchesFilter = IdlerPickerFilter switch
            {
                IdlerPickerFilterKind.Games => game.IsStandardGame && (game.IsInstalled || game.IsOwned),
                IdlerPickerFilterKind.Installed => game.IsInstalled,
                IdlerPickerFilterKind.Favorites => game.IsFavorite,
                _ => true,
            };

            if (!matchesFilter)
            {
                continue;
            }

            if (!string.IsNullOrEmpty(query) &&
                !game.Name.Contains(query, StringComparison.OrdinalIgnoreCase) &&
                !game.AppIdBadge.Contains(query, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            matching.Add(game);
        }

        FilteredIdlerPickerGames.ReplaceAll(matching
            .OrderByDescending(g => g.IsFavorite)
            .ThenBy(g => g.IsIdling));

        HasFilteredIdlerPickerEmpty = FilteredIdlerPickerGames.Count == 0;
        IdlerPickerMatchText = $"Showing {matching.Count} of {total}";

        PrefetchMissingHeaders();
    }

    private void UpdatePickerSelectionSummary()
    {
        int count = 0;
        foreach (var g in _allGames)
        {
            if (g.IsSelectedForIdle && !g.IsIdling && !g.IsHidden)
            {
                count++;
            }
        }
        SelectedPickerCount = count;
    }

    private void RebuildGameRows()
    {
        int cols = Math.Max(1, GridColumns);
        var rows = new List<GameRowGroup>((FilteredGames.Count + cols - 1) / cols);
        for (int i = 0; i < FilteredGames.Count; i += cols)
        {
            int count = Math.Min(cols, FilteredGames.Count - i);
            var slice = new List<GameItemViewModel>(count);
            for (int j = 0; j < count; j++)
            {
                slice.Add(FilteredGames[i + j]);
            }
            rows.Add(new GameRowGroup(slice));
        }
        FilteredGameRows.ReplaceAll(rows);
    }
}
