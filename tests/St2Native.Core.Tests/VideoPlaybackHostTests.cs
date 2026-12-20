using St2Native.Core.Migration.Maui;
using St2Native.Core.Workspace;
using Xunit;

namespace St2Native.Core.Tests;

public class VideoPlaybackHostTests
{
    [Fact]
    public void Video_is_a_catalog_widget_with_MAUI_player_props()
    {
        Assert.True(BuiltInClassCatalog.IsWidgetClass("Video"));
        Assert.True(BuiltInClassCatalog.IsWidgetProp("source:"));
        Assert.True(BuiltInClassCatalog.IsWidgetProp("autoPlay:"));
        Assert.True(BuiltInClassCatalog.IsWidgetProp("transportControls:"));
        Assert.True(BuiltInClassCatalog.IsWidgetProp("isLooping:"));
        Assert.True(BuiltInClassCatalog.IsWidgetProp("playState:"));
    }

    [Fact]
    public void Every_host_reuses_the_platform_player()
    {
        var repo = HostParityReport.TryFindRepoRoot(AppContext.BaseDirectory)
            ?? HostParityReport.TryFindRepoRoot(Directory.GetCurrentDirectory());
        Assert.NotNull(repo);
        var row = HostParityReport.Evaluate(repo!).Single(r => r.Subject == "VideoPlayback");
        Assert.True(row.Live && row.Swift && row.Kotlin);

        var live = File.ReadAllText(Path.Combine(repo!, "src", "SmalltalkBrowser", "LiveVideoControl.cs"));
        var native = File.ReadAllText(Path.Combine(repo!, "src", "SmalltalkBrowser", "Native", "LiveVideo", "LiveVideo.swift"));
        var kotlin = File.ReadAllText(Path.Combine(repo!, "src", "St2Native.Core", "Emitters", "KotlinAndroidEmitter.cs"));
        var swift = File.ReadAllText(Path.Combine(repo!, "src", "St2Native.Core", "Emitters", "SwiftEmitter.cs"));
        Assert.Contains("NativeControlHost", live, StringComparison.Ordinal);
        Assert.Contains("AVPlayerView", native, StringComparison.Ordinal);
        Assert.Contains("android.widget.VideoView", kotlin, StringComparison.Ordinal);
        Assert.Contains("android.widget.MediaController", kotlin, StringComparison.Ordinal);
        Assert.Contains("AVPlayerViewController", swift, StringComparison.Ordinal);
    }

    [Fact]
    public void Video_transport_and_media_pick_props_are_catalog_widget_props()
    {
        foreach (var prop in new[] { "seekTo:", "videoKey:", "onStatusChanged:", "onPositionChanged:", "onDurationChanged:", "pickMedia:", "onMediaPicked:" })
            Assert.True(BuiltInClassCatalog.IsWidgetProp(prop), prop);
    }

    [Fact]
    public void Every_host_reports_video_status_and_opens_the_media_picker()
    {
        var repo = HostParityReport.TryFindRepoRoot(AppContext.BaseDirectory)
            ?? HostParityReport.TryFindRepoRoot(Directory.GetCurrentDirectory());
        Assert.NotNull(repo);
        foreach (var subject in new[] { "VideoTransport", "MediaPick" })
        {
            var row = HostParityReport.Evaluate(repo!).Single(r => r.Subject == subject);
            Assert.True(row.Live && row.Swift && row.Kotlin, subject);
        }

        var native = File.ReadAllText(Path.Combine(repo!, "src", "SmalltalkBrowser", "Native", "LiveVideo", "LiveVideo.swift"));
        var kotlin = File.ReadAllText(Path.Combine(repo!, "src", "St2Native.Core", "Emitters", "KotlinAndroidEmitter.cs"));
        var swift = File.ReadAllText(Path.Combine(repo!, "src", "St2Native.Core", "Emitters", "SwiftEmitter.cs"));
        Assert.Contains("TalkDSL_Video_SetCallback", native, StringComparison.Ordinal);
        Assert.Contains("TalkDSL_Video_Seek", native, StringComparison.Ordinal);
        Assert.Contains("ActivityResultContracts.PickVisualMedia", kotlin, StringComparison.Ordinal);
        Assert.Contains("UIImagePickerController", swift, StringComparison.Ordinal);
    }

    [Fact]
    public void Code_behind_transport_handlers_are_classified()
    {
        const string code = """
            void OnPlayPauseButtonClicked(object sender, EventArgs args)
            {
                if (video.Status == VideoStatus.Playing) { video.Pause(); }
                else if (video.Status == VideoStatus.Paused) { video.Play(); }
            }
            void OnStopButtonClicked(object sender, EventArgs args) { video.Stop(); }
            void OnOther(object sender, EventArgs args) { other.Play(); }
            """;
        var handlers = MauiVideoHoister.TransportHandlers(code, "video").ToList();
        Assert.Contains(("OnPlayPauseButtonClicked", "toggle"), handlers);
        Assert.Contains(("OnStopButtonClicked", "stop"), handlers);
        Assert.DoesNotContain(handlers, h => h.Handler == "OnOther");

        const string pick = """
            async void OnShowVideoLibraryClicked(object sender, EventArgs e)
            {
                var picked = await MediaPicker.PickVideosAsync(new MediaPickerOptions { SelectionLimit = 1 });
                video.Source = new FileVideoSource { File = picked.First().FullPath };
            }
            """;
        Assert.Equal([("OnShowVideoLibraryClicked", "video")], MauiVideoHoister.PickHandlers(pick, "video").ToList());
    }

    [Fact]
    public void Ios_project_bundles_local_video_clips_without_registering_them_as_fonts()
    {
        var dir = Path.Combine(Path.GetTempPath(), "ios-video-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var clip = Path.Combine(dir, "AppleVideo.mp4");
            File.WriteAllBytes(clip, [0, 0, 0, 24]);
            var ios = Path.Combine(dir, "SwiftIOS");
            St2Native.Core.Emitters.SwiftIosEmitter.WriteProject(
                ios, Path.Combine(dir, "App.swift"), Path.Combine(dir, "main.swift"), "App", null,
                mediaPaths: [clip]);
            Assert.True(File.Exists(Path.Combine(ios, "Fonts", "AppleVideo.mp4")));
            var pbx = File.ReadAllText(Path.Combine(ios, "App.xcodeproj", "project.pbxproj"));
            Assert.Contains("AppleVideo.mp4 in Resources", pbx, StringComparison.Ordinal);
            Assert.DoesNotContain("AppleVideo.mp4", File.ReadAllText(Path.Combine(ios, "Info.plist")), StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void Nested_ResourceVideoSource_picks_the_apple_file_for_Live()
    {
        var doc = System.Xml.Linq.XDocument.Parse(
            """
            <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                         xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                         xmlns:controls="clr-namespace:Test">
              <controls:Video IsLooping="true">
                <controls:Video.Source>
                  <controls:ResourceVideoSource>
                    <controls:ResourceVideoSource.Path>
                      <OnPlatform x:TypeArguments="x:String">
                        <On Platform="Android" Value="AndroidVideo.mp4" />
                        <On Platform="MacCatalyst" Value="AppleVideo.mp4" />
                      </OnPlatform>
                    </controls:ResourceVideoSource.Path>
                  </controls:ResourceVideoSource>
                </controls:Video.Source>
              </controls:Video>
            </ContentPage>
            """,
            System.Xml.Linq.LoadOptions.SetLineInfo);
        Assert.Equal("AppleVideo.mp4", MauiVideoHoister.NestedSource(doc, 4));
    }
}
