import Foundation
#if canImport(UIKit)
import UIKit
#endif
#if canImport(DeclaredAgeRange)
import DeclaredAgeRange
#endif

/// TalkDSL binding for MAUI AgeSignalService.iOS (Declared Age Range).
public enum AgeSignalsAppleBridge {
    public static func checkAgeSignals() -> [String: Any?] {
        #if os(iOS) && canImport(DeclaredAgeRange)
        return DeclaredAgeRangeQuery.run(minimumAge: 13)
        #else
        return unavailable("Declared Age Range is available on iOS.")
        #endif
    }

    static func unavailable(_ message: String) -> [String: Any?] {
        [
            "ok": false,
            "declined": false,
            "userStatus": "",
            "minAge": nil,
            "maxAge": nil,
            "method": "AppleDeclaredAgeRange",
            "installId": "",
            "error": message,
            "source": "apple"
        ]
    }

    static func declined() -> [String: Any?] {
        [
            "ok": false,
            "declined": true,
            "userStatus": "",
            "minAge": nil,
            "maxAge": nil,
            "method": "AppleDeclaredAgeRange",
            "installId": "",
            "error": "User declined to share age information",
            "source": "apple"
        ]
    }
}

#if os(iOS) && canImport(DeclaredAgeRange)
enum DeclaredAgeRangeQuery {
    static func run(minimumAge: Int) -> [String: Any?] {
        let controller: UIViewController? = {
            if Thread.isMainThread { return keyController() }
            return DispatchQueue.main.sync { keyController() }
        }()
        guard let controller else {
            return AgeSignalsAppleBridge.unavailable(
                "Unable to get UIViewController. Ensure the app is running with a visible window.")
        }

        let semaphore = DispatchSemaphore(value: 0)
        var payload = AgeSignalsAppleBridge.unavailable("No response received")
        Task {
            do {
                let response = try await AgeRangeService.shared.requestAgeRange(
                    ageGates: minimumAge, in: controller)
                payload = map(response, minimumAge: minimumAge)
            } catch {
                payload = AgeSignalsAppleBridge.unavailable(
                    "Declared Age Range API error:\n\(error.localizedDescription)")
            }
            semaphore.signal()
        }
        semaphore.wait()
        return payload
    }

    private static func map(_ response: AgeRangeResponse, minimumAge: Int) -> [String: Any?] {
        switch response {
        case .declinedSharing:
            return AgeSignalsAppleBridge.declined()
        case .sharing(let range):
            let lower = range.lowerBound ?? 0
            let upper = range.upperBound
            let meets = lower >= minimumAge
            var row = AgeSignalsAppleBridge.unavailable("")
            row["ok"] = meets
            row["declined"] = false
            row["minAge"] = lower
            row["maxAge"] = upper
            row["error"] = meets
                ? ""
                : "Age requirement not met. Required: \(minimumAge)+, Declared: \(lower)-\(upper.map(String.init) ?? "∞")"
            return row
        @unknown default:
            return AgeSignalsAppleBridge.unavailable("Unknown response type")
        }
    }

    private static func keyController() -> UIViewController? {
        let scene = UIApplication.shared.connectedScenes
            .compactMap { $0 as? UIWindowScene }
            .first { $0.activationState == .foregroundActive }
        return scene?.windows.first { $0.isKeyWindow }?.rootViewController
    }
}
#endif
