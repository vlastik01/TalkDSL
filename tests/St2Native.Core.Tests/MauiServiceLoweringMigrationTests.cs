using St2Native.Core.Interpreter;
using St2Native.Core.Migration.Maui;
using Xunit;

namespace St2Native.Core.Tests;

/// <summary>
/// A C# Markup page over a Refit API: the UI, the refresh command, JSON decoding, the sorted insert,
/// alerts, and the browser launch all migrate without hand porting, and the result runs in the interpreter.
/// </summary>
[Collection("MauiCatalogEnv")]
public class MauiServiceLoweringMigrationTests
{
    [Fact]
    public void CSharp_markup_page_with_refit_view_model_migrates_to_runnable_mvu()
    {
        var dir = Path.Combine(Path.GetTempPath(), "ss-svc-" + Guid.NewGuid().ToString("N"));
        var outDir = Path.Combine(dir, "out");
        var prev = Environment.GetEnvironmentVariable(MauiResolvedGapStore.CatalogEnvVar);
        Environment.SetEnvironmentVariable(MauiResolvedGapStore.CatalogEnvVar, Path.Combine(dir, "catalog"));
        try
        {
            WriteFixture(dir);
            var result = MauiMigrator.Migrate(dir, outDir);
            Assert.True(result.ValidationSucceeded, result.ValidationError);
            var st = File.ReadAllText(result.GeneratedFiles.First(f => f.Contains("Shared") && f.EndsWith(".st")));
            Assert.Contains("Http get: 'https://api.example.com/v0/top.json'", st);
            Assert.Contains("'https://api.example.com/v0/item/' , (id) asString , '.json'", st);
            Assert.Contains("withCmd: (Cmd delay: 0 msg: #{ #type -> #refresh })", st);
            Assert.Contains("(acc size < 3)", st);
            Assert.Contains("Launcher openUrl:", st);
            Assert.Contains("backgroundColor: '#FF6601'", st);
            Assert.Contains("(model at: #popupButton) asString", st);
            Assert.DoesNotContain("refreshDone", st);
            Assert.DoesNotContain(result.Diagnostics, d => d.Severity == MauiDiagnosticSeverity.Gap &&
                                                          d.Message.Contains("not lowered", StringComparison.Ordinal));

            var ws = new St2Native.Core.Workspace.SmalltalkWorkspace(outDir);
            ws.Reload();
            var interp = ws.Interpreter;
            var app = interp.Evaluate("NewsPageApp new");
            var (model, _) = StTransition.Unwrap(interp.SendMessage(app, "init"));

            object? Update(string msg)
            {
                var (next, _) = StTransition.Unwrap(interp.SendMessage(app, "update:model:", interp.Evaluate(msg), model));
                return model = next;
            }

            object? At(object? dict, string key) =>
                ((Dictionary<object, object?>)dict!).First(kv => kv.Key.ToString()!.Contains(key)).Value;

            Update("#{ #type -> #refresh }");
            Assert.Equal(true, At(model, "isRefreshing"));
            Update("#{ #type -> #refreshIds. #payload -> '[11, 12, 13, 14]'. #generation -> 1 }");
            Assert.Equal(3, Convert.ToInt32(At(model, "refreshPending")));
            Update("#{ #type -> #refreshItem. #payload -> '{\"id\": 11, \"by\": \"ann\", \"score\": 5, \"title\": \"Low\", \"url\": \"https://a\"}'. #generation -> 1 }");
            Update("#{ #type -> #refreshItem. #payload -> '{\"id\": 12, \"by\": \"bob\", \"score\": 50, \"title\": \"High\"}'. #generation -> 1 }");
            Update("#{ #type -> #refreshItem. #payload -> '{\"id\": 99, \"score\": 70, \"title\": \"Stale\"}'. #generation -> 0 }");
            Update("#{ #type -> #refreshItem. #payload -> '{\"id\": 13, \"by\": \"cy\", \"score\": 20, \"title\": \"Mid\"}'. #generation -> 1 }");

            var stories = Assert.IsAssignableFrom<IList<object?>>(At(model, "stories"));
            Assert.Equal(new[] { "High", "Mid", "Low" }, stories.Select(s => At(s, "title")?.ToString()));
            Assert.Equal("50 points by bob", At(stories[0], "summary"));
            Assert.Equal(false, At(model, "isRefreshing"));

            Update("#{ #type -> #handleSelectionChanged. #value -> #{ #title -> 'Ask'. #url -> '' } }");
            Assert.Equal("No link", At(model, "popupTitle")?.ToString());
            Assert.Equal("Got it", At(model, "popupButton")?.ToString());
        }
        finally
        {
            Environment.SetEnvironmentVariable(MauiResolvedGapStore.CatalogEnvVar, prev);
            try { Directory.Delete(dir, recursive: true); } catch { /* best-effort */ }
        }
    }

    [Fact]
    public void ParseJson_decodes_objects_arrays_and_numbers_in_the_interpreter()
    {
        var interp = new SmalltalkInterpreter(Path.GetTempPath(), new(), new());
        var value = interp.Evaluate("'{\"a\": [1, 2.5, true, null], \"b\": \"x\\u00e9\"}' parseJson");
        var dict = Assert.IsType<Dictionary<object, object?>>(value);
        var list = Assert.IsAssignableFrom<IList<object?>>(dict.First(kv => kv.Key.ToString() == "a").Value);
        Assert.Equal(1, Convert.ToInt32(list[0]));
        Assert.Equal(2.5, Convert.ToDouble(list[1]));
        Assert.Equal(true, list[2]);
        Assert.Null(list[3]);
        Assert.Equal("xé", dict.First(kv => kv.Key.ToString() == "b").Value);
    }

    static void WriteFixture(string dir)
    {
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "News.csproj"), """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><TargetFramework>net9.0</TargetFramework><UseMaui>true</UseMaui></PropertyGroup>
            </Project>
            """);
        File.WriteAllText(Path.Combine(dir, "App.cs"), """
            using Microsoft.Maui.Controls;
            namespace News;
            public class App : Application
            {
                public App() => MainPage = new NavigationPage(new NewsPage()) { BarBackgroundColor = Color.FromArgb("#FF6601"), BarTextColor = Colors.Black };
            }
            """);
        File.WriteAllText(Path.Combine(dir, "Api.cs"), """
            using System.Collections.Generic;
            using System.Threading.Tasks;
            using Newtonsoft.Json;
            using Refit;
            namespace News;
            public interface INewsApi
            {
                [Get("/top.json")] Task<IReadOnlyList<string>> GetTopIds();
                [Get("/item/{id}.json")] Task<Story> GetStory(string id);
            }
            public static class NewsService
            {
                static readonly INewsApi Client = RestService.For<INewsApi>("https://api.example.com/v0");
                public static Task<IReadOnlyList<string>> GetTopIds() => Client.GetTopIds();
                public static Task<Story> GetStory(string id) => Client.GetStory(id);
            }
            public class Story
            {
                [JsonProperty("id")] public long Id { get; set; }
                [JsonProperty("by")] public string Author { get; set; } = "";
                [JsonProperty("score")] public int Score { get; set; }
                [JsonProperty("title")] public string Title { get; set; } = "";
                [JsonProperty("url")] public string Url { get; set; } = "";
                public string Summary => $"{Score} points by {Author}";
            }
            """);
        File.WriteAllText(Path.Combine(dir, "NewsViewModel.cs"), """
            using System;
            using System.Collections.Generic;
            using System.Collections.ObjectModel;
            using System.Linq;
            using System.Threading.Tasks;
            using System.Windows.Input;
            using AsyncAwaitBestPractices;
            using AsyncAwaitBestPractices.MVVM;
            namespace News;
            public class NewsViewModel : BaseViewModel
            {
                readonly WeakEventManager<string> _failed = new();
                bool _isRefreshing;
                ICommand? _refreshCommand;
                public event EventHandler<string> RefreshFailed { add => _failed.AddEventHandler(value); remove => _failed.RemoveEventHandler(value); }
                public ObservableCollection<Story> Stories { get; } = new();
                public ICommand RefreshCommand => _refreshCommand ??= new AsyncCommand(ExecuteRefresh);
                public bool IsRefreshing { get => _isRefreshing; set => SetProperty(ref _isRefreshing, value); }

                async Task ExecuteRefresh()
                {
                    Stories.Clear();
                    try
                    {
                        await foreach (var story in GetStories(3))
                        {
                            if (!Stories.Any(x => x.Title.Equals(story.Title)))
                                InsertSorted(Stories, (a, b) => b.Score.CompareTo(a.Score), story);
                        }
                    }
                    catch (Exception e)
                    {
                        _failed.RaiseEvent(this, e.Message, nameof(RefreshFailed));
                    }
                    finally
                    {
                        IsRefreshing = false;
                    }
                }

                async IAsyncEnumerable<Story> GetStories(int count)
                {
                    var ids = await NewsService.GetTopIds().ConfigureAwait(false);
                    var tasks = ids.Select(NewsService.GetStory).ToList();
                    while (tasks.Any() && count-- > 0)
                    {
                        var done = await Task.WhenAny(tasks).ConfigureAwait(false);
                        tasks.Remove(done);
                        yield return await done.ConfigureAwait(false);
                    }
                }

                void InsertSorted<T>(ObservableCollection<T> collection, Comparison<T> comparison, T item)
                {
                    int index = 0;
                    foreach (var existing in collection)
                    {
                        if (comparison(existing, item) >= 0) { collection.Insert(index, item); return; }
                        index++;
                    }
                    collection.Insert(index, item);
                }
            }
            public abstract class BaseViewModel : System.ComponentModel.INotifyPropertyChanged
            {
                public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
                protected void SetProperty<T>(ref T field, T value) { field = value; }
            }
            """);
        File.WriteAllText(Path.Combine(dir, "NewsPage.cs"), """
            using System.Linq;
            using CommunityToolkit.Maui.Markup;
            using Microsoft.Maui.Controls;
            using Microsoft.Maui.ApplicationModel;
            namespace News;
            public class NewsPage : ContentPage
            {
                readonly RefreshView _refreshView;
                public NewsPage()
                {
                    var vm = new NewsViewModel();
                    BindingContext = vm;
                    Title = "Top Stories";
                    vm.RefreshFailed += HandleRefreshFailed;
                    Content = new RefreshView
                    {
                        Content = new CollectionView
                        {
                            BackgroundColor = Color.FromArgb("#F6F6EF"),
                            SelectionMode = SelectionMode.Single,
                            ItemTemplate = new DataTemplate(() => new Label().Bind(Label.TextProperty, nameof(Story.Summary)))
                        }.Bind(CollectionView.ItemsSourceProperty, nameof(NewsViewModel.Stories))
                         .Invoke(c => c.SelectionChanged += HandleSelectionChanged)
                    }.Bind(RefreshView.IsRefreshingProperty, nameof(NewsViewModel.IsRefreshing))
                     .Bind(RefreshView.CommandProperty, nameof(NewsViewModel.RefreshCommand))
                     .Assign(out _refreshView);
                }

                protected override void OnAppearing()
                {
                    base.OnAppearing();
                    _refreshView.IsRefreshing = true;
                }

                async void HandleSelectionChanged(object? sender, SelectionChangedEventArgs e)
                {
                    var view = (CollectionView)sender!;
                    view.SelectedItem = null;
                    if (e.CurrentSelection.FirstOrDefault() is Story story)
                    {
                        if (!string.IsNullOrEmpty(story.Url))
                            await Browser.OpenAsync(story.Url);
                        else
                            await DisplayAlert("No link", "This story has no url", "Got it");
                    }
                }

                void HandleRefreshFailed(object? sender, string message) =>
                    MainThread.BeginInvokeOnMainThread(async () => await DisplayAlert("Refresh failed", message, "OK"));
            }
            """);
    }
}
