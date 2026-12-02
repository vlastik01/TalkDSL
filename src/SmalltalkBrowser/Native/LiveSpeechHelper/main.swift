import Foundation
import Speech
import AVFoundation

// Live Avalonia SpeechToText helper — JSON lines on stdout:
//   {"type":"state","text":"Listening"}
//   {"type":"partial","text":"..."}
//   {"type":"final","text":"..."}
//   {"type":"error","text":"..."}
// Write "stop" on stdin to end audio and emit a final result.

let args = CommandLine.arguments
var localeId = "en-US"
var onDevice = false
var i = 1
while i < args.count {
    switch args[i] {
    case "--locale":
        i += 1
        if i < args.count { localeId = args[i] }
    case "--on-device":
        i += 1
        if i < args.count { onDevice = (args[i] as NSString).boolValue }
    default:
        break
    }
    i += 1
}

func emit(_ type: String, _ text: String) {
    let escaped = text
        .replacingOccurrences(of: "\\", with: "\\\\")
        .replacingOccurrences(of: "\"", with: "\\\"")
        .replacingOccurrences(of: "\n", with: "\\n")
        .replacingOccurrences(of: "\r", with: "\\r")
    fputs("{\"type\":\"\(type)\",\"text\":\"\(escaped)\"}\n", stdout)
    fflush(stdout)
}

let speechStatus = SFSpeechRecognizer.authorizationStatus()
if speechStatus == .denied || speechStatus == .restricted {
    emit("error", "Speech recognition permission denied")
    exit(1)
}

let authGroup = DispatchGroup()
if speechStatus == .notDetermined {
    authGroup.enter()
    SFSpeechRecognizer.requestAuthorization { status in
        if status != .authorized {
            emit("error", "Speech recognition not authorized")
            exit(1)
        }
        authGroup.leave()
    }
    authGroup.wait()
}

switch AVCaptureDevice.authorizationStatus(for: .audio) {
case .authorized:
    break
case .notDetermined:
    authGroup.enter()
    AVCaptureDevice.requestAccess(for: .audio) { granted in
        if !granted {
            emit("error", "Microphone permission denied")
            exit(1)
        }
        authGroup.leave()
    }
    authGroup.wait()
case .denied, .restricted:
    emit("error", "Microphone permission denied")
    exit(1)
@unknown default:
    emit("error", "Microphone permission unknown")
    exit(1)
}

guard let recognizer = SFSpeechRecognizer(locale: Locale(identifier: localeId)) else {
    emit("error", "Speech recognizer unavailable for \(localeId)")
    exit(1)
}
if !recognizer.isAvailable {
    emit("error", "Speech recognizer is not available")
    exit(1)
}
if onDevice && !recognizer.supportsOnDeviceRecognition {
    emit("error", "On-device recognition is not supported for \(localeId)")
    exit(1)
}

let audioEngine = AVAudioEngine()
let request = SFSpeechAudioBufferRecognitionRequest()
request.shouldReportPartialResults = true
request.requiresOnDeviceRecognition = onDevice

let input = audioEngine.inputNode
let format = input.outputFormat(forBus: 0)
if format.channelCount == 0 || format.sampleRate == 0 {
    emit("error", "No microphone input format available")
    exit(1)
}

input.installTap(onBus: 0, bufferSize: 1024, format: format) { buffer, _ in
    request.append(buffer)
}

var lastText = ""
var finished = false
let lock = NSLock()

func finishIfNeeded(_ type: String, _ text: String) {
    lock.lock()
    defer { lock.unlock() }
    if finished { return }
    finished = true
    emit(type, text)
}

let recognitionTask = recognizer.recognitionTask(with: request) { result, error in
    if let result = result {
        let text = result.bestTranscription.formattedString
        lastText = text
        if result.isFinal {
            finishIfNeeded("final", text)
        } else {
            emit("partial", text)
        }
    }
    if let error = error as NSError? {
        // Cancellation after stop is expected — prefer last partial as final.
        if error.domain == "kAFAssistantErrorDomain" && error.code == 216 {
            finishIfNeeded("final", lastText)
            return
        }
        if error.code == 1 || error.localizedDescription.lowercased().contains("cancel") {
            finishIfNeeded("final", lastText)
            return
        }
        finishIfNeeded("error", error.localizedDescription)
    }
}

do {
    audioEngine.prepare()
    try audioEngine.start()
    emit("state", "Listening")
} catch {
    emit("error", error.localizedDescription)
    exit(1)
}

DispatchQueue.global(qos: .userInitiated).async {
    while let line = readLine() {
        let trimmed = line.trimmingCharacters(in: .whitespacesAndNewlines).lowercased()
        if trimmed == "stop" {
            request.endAudio()
            audioEngine.stop()
            audioEngine.inputNode.removeTap(onBus: 0)
            // Give the recognizer a moment to finalize; then force-complete.
            DispatchQueue.global().asyncAfter(deadline: .now() + 1.5) {
                finishIfNeeded("final", lastText)
                recognitionTask.cancel()
            }
            break
        }
    }
}

while true {
    lock.lock()
    let done = finished
    lock.unlock()
    if done { break }
    RunLoop.current.run(mode: .default, before: Date(timeIntervalSinceNow: 0.05))
}

exit(0)
