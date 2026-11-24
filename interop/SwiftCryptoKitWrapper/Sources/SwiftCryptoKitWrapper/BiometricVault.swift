import Foundation
import CryptoKit

@objcMembers public class BiometricVault: NSObject {
    public override init() { super.init() }

    public func sealSecret(_ plainText: String, keySeed: String) -> String {
        let keyData = SHA256.hash(data: Data(keySeed.utf8))
        let key = SymmetricKey(data: keyData)
        let sealed = try! AES.GCM.seal(Data(plainText.utf8), using: key)
        return sealed.combined!.base64EncodedString()
    }
}
