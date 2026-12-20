import AppKit
import AVFoundation
import AVKit

// Live Avalonia Video helper — AVPlayerView as an NSView for NativeControlHost.
// MAUI's Mac Catalyst Video handler hosts AVPlayerViewController; this is the AppKit counterpart.
// Exports:
//   TalkDSL_Video_Create() -> retained AVPlayerView*
//   TalkDSL_Video_Configure(view, source, autoPlay, controls, loop) — URL or absolute file path
//   TalkDSL_Video_Command(view, cmd) — 0 play, 1 pause, 2 stop (pause + rewind)
//   TalkDSL_Video_Seek(view, seconds)
//   TalkDSL_Video_SetCallback(view, callback, context) — callback(context, kind, value):
//     kind 0 status (0 notReady, 1 playing, 2 paused), kind 1 position seconds, kind 2 duration seconds
//   TalkDSL_Video_Release(view)

public typealias TalkDSLVideoCallback = @convention(c) (UnsafeMutableRawPointer?, Int32, Double) -> Void

final class TalkDSLVideoView: AVPlayerView {
    var currentSource: String?
    var looping = false
    var endObserver: NSObjectProtocol?
    var callback: TalkDSLVideoCallback?
    var context: UnsafeMutableRawPointer?
    var timeObserver: Any?
    var rateObservation: NSKeyValueObservation?
    var itemObservation: NSKeyValueObservation?
    var lastStatus: Int32 = -1
    var lastDuration: Double = -1

    func report(_ kind: Int32, _ value: Double) {
        callback?(context, kind, value)
    }

    func reportStatus() {
        var status: Int32 = 0
        if let item = player?.currentItem, item.status == .readyToPlay {
            status = (player?.rate ?? 0) > 0 ? 1 : 2
        }
        if status != lastStatus {
            lastStatus = status
            report(0, Double(status))
        }
        if let item = player?.currentItem, item.status == .readyToPlay {
            let d = item.duration.seconds
            if d.isFinite && d != lastDuration {
                lastDuration = d
                report(2, d)
            }
        }
    }

    func observe() {
        guard let player else { return }
        rateObservation = player.observe(\.rate, options: [.new]) { [weak self] _, _ in
            DispatchQueue.main.async { self?.reportStatus() }
        }
        timeObserver = player.addPeriodicTimeObserver(
            forInterval: CMTime(seconds: 0.5, preferredTimescale: 600), queue: .main
        ) { [weak self] time in
            guard let self else { return }
            self.reportStatus()
            if time.seconds.isFinite { self.report(1, time.seconds) }
        }
    }

    func observeItem(_ item: AVPlayerItem?) {
        itemObservation = item?.observe(\.status, options: [.new]) { [weak self] _, _ in
            DispatchQueue.main.async { self?.reportStatus() }
        }
    }

    func tearDown() {
        if let timeObserver { player?.removeTimeObserver(timeObserver) }
        timeObserver = nil
        rateObservation = nil
        itemObservation = nil
        callback = nil
        if let endObserver { NotificationCenter.default.removeObserver(endObserver) }
        endObserver = nil
    }
}

@_cdecl("TalkDSL_Video_Create")
public func TalkDSL_Video_Create() -> UnsafeMutableRawPointer {
    let v = TalkDSLVideoView(frame: NSRect(x: 0, y: 0, width: 100, height: 100))
    v.autoresizingMask = [.width, .height]
    v.videoGravity = .resizeAspect
    v.controlsStyle = .floating
    v.wantsLayer = true
    v.layer?.backgroundColor = NSColor.black.cgColor
    v.player = AVPlayer()
    v.observe()
    return Unmanaged.passRetained(v).toOpaque()
}

@_cdecl("TalkDSL_Video_SetCallback")
public func TalkDSL_Video_SetCallback(
    _ view: UnsafeMutableRawPointer,
    _ callback: TalkDSLVideoCallback?,
    _ context: UnsafeMutableRawPointer?
) {
    let v = Unmanaged<TalkDSLVideoView>.fromOpaque(view).takeUnretainedValue()
    v.callback = callback
    v.context = context
    v.lastStatus = -1
    v.lastDuration = -1
    v.reportStatus()
}

@_cdecl("TalkDSL_Video_Configure")
public func TalkDSL_Video_Configure(
    _ view: UnsafeMutableRawPointer,
    _ source: UnsafePointer<CChar>?,
    _ autoPlay: Int32,
    _ controls: Int32,
    _ loop: Int32
) {
    let v = Unmanaged<TalkDSLVideoView>.fromOpaque(view).takeUnretainedValue()
    v.controlsStyle = controls != 0 ? .floating : .none
    v.looping = loop != 0
    let raw = source.map { String(cString: $0) }?.trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
    guard raw != v.currentSource else { return }
    v.currentSource = raw
    v.lastDuration = -1
    if let endObserver = v.endObserver {
        NotificationCenter.default.removeObserver(endObserver)
        v.endObserver = nil
    }
    guard !raw.isEmpty, let url = resolveUrl(raw) else {
        v.player?.replaceCurrentItem(with: nil)
        v.observeItem(nil)
        v.reportStatus()
        return
    }
    let item = AVPlayerItem(url: url)
    v.player?.replaceCurrentItem(with: item)
    v.observeItem(item)
    v.endObserver = NotificationCenter.default.addObserver(
        forName: .AVPlayerItemDidPlayToEndTime, object: item, queue: .main
    ) { [weak v] _ in
        guard let v, v.looping else { return }
        v.player?.seek(to: .zero)
        v.player?.play()
    }
    if autoPlay != 0 { v.player?.play() }
    v.reportStatus()
}

@_cdecl("TalkDSL_Video_Command")
public func TalkDSL_Video_Command(_ view: UnsafeMutableRawPointer, _ cmd: Int32) {
    let v = Unmanaged<TalkDSLVideoView>.fromOpaque(view).takeUnretainedValue()
    switch cmd {
    case 0: v.player?.play()
    case 1: v.player?.pause()
    default:
        v.player?.pause()
        v.player?.seek(to: .zero)
        v.report(1, 0)
    }
}

@_cdecl("TalkDSL_Video_Seek")
public func TalkDSL_Video_Seek(_ view: UnsafeMutableRawPointer, _ seconds: Double) {
    let v = Unmanaged<TalkDSLVideoView>.fromOpaque(view).takeUnretainedValue()
    guard seconds.isFinite, seconds >= 0 else { return }
    v.player?.seek(to: CMTime(seconds: seconds, preferredTimescale: 600),
                   toleranceBefore: .zero, toleranceAfter: .zero)
}

@_cdecl("TalkDSL_Video_Release")
public func TalkDSL_Video_Release(_ view: UnsafeMutableRawPointer) {
    let v = Unmanaged<TalkDSLVideoView>.fromOpaque(view).takeUnretainedValue()
    v.tearDown()
    v.player?.pause()
    v.player?.replaceCurrentItem(with: nil)
    Unmanaged<TalkDSLVideoView>.fromOpaque(view).release()
}

private func resolveUrl(_ raw: String) -> URL? {
    let lower = raw.lowercased()
    if lower.hasPrefix("http://") || lower.hasPrefix("https://") || lower.hasPrefix("file://") {
        return URL(string: raw)
    }
    return URL(fileURLWithPath: raw)
}
