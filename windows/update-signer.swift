import Foundation
import Security
import CryptoKit

// Only the release Mac needs a keychain. Verification uses the repository public key.
func fail(_ message: String) -> Never {
    FileHandle.standardError.write(Data((message + "\n").utf8))
    exit(1)
}

func signingKey(create: Bool) -> SecKey {
    let label = "CodexRing Windows Updates v2"
    let tag = Data("com.github.freezezhang.codex-ring.windows-updates.v2".utf8)
    let query: [CFString: Any] = [
        kSecClass: kSecClassKey, kSecAttrKeyClass: kSecAttrKeyClassPrivate,
        kSecAttrKeyType: kSecAttrKeyTypeECSECPrimeRandom, kSecAttrApplicationTag: tag,
        kSecReturnRef: true
    ]
    var result: CFTypeRef?
    let status = SecItemCopyMatching(query as CFDictionary, &result)
    if status == errSecSuccess { return result as! SecKey }
    guard create, status == errSecItemNotFound else { fail("Windows signing key unavailable (\(status)).") }
    let attributes: [CFString: Any] = [
        kSecAttrKeyType: kSecAttrKeyTypeECSECPrimeRandom, kSecAttrKeySizeInBits: 256,
        kSecPrivateKeyAttrs: [
            kSecAttrLabel: label, kSecAttrApplicationTag: tag,
            kSecAttrIsPermanent: true, kSecAttrIsExtractable: false, kSecAttrCanSign: true
        ] as [CFString: Any]
    ]
    var error: Unmanaged<CFError>?
    guard let key = SecKeyCreateRandomKey(attributes as CFDictionary, &error) else {
        fail("Cannot create key: \(String(describing: error?.takeRetainedValue()))")
    }
    return key
}

func publicKey(_ key: SecKey) throws -> P256.Signing.PublicKey {
    guard let pub = SecKeyCopyPublicKey(key),
          let data = SecKeyCopyExternalRepresentation(pub, nil) else { fail("Cannot read public key.") }
    return try P256.Signing.PublicKey(x963Representation: data as Data)
}

let args = CommandLine.arguments
if args.count == 2, args[1] == "initialize" {
    print(try publicKey(signingKey(create: true)).pemRepresentation)
    exit(0)
}
guard args.count == 4, ["sign", "verify"].contains(args[1]) else {
    fail("Usage: windows-signer initialize | (sign|verify) public-key.pem portable.exe")
}
let pin = try String(contentsOfFile: args[2], encoding: .utf8)
let verifier = try P256.Signing.PublicKey(pemRepresentation: pin)
let file = URL(fileURLWithPath: args[3])
let name = file.lastPathComponent
guard name.range(of: #"^CodexRing-[0-9]+\.[0-9]+\.[0-9]+-Windows-x64\.exe$"#, options: .regularExpression) != nil
    else { fail("Unexpected Windows package name.") }
let exe = try Data(contentsOf: file, options: .mappedIfSafe)
guard exe.starts(with: [0x4d, 0x5a]), exe.range(of: Data(pin.trimmingCharacters(in: .whitespacesAndNewlines).utf8)) != nil
    else { fail("Missing Windows executable or embedded update public key.") }
let digest = SHA256.hash(data: exe).map { String(format: "%02X", $0) }.joined()
let message = Data("\(name)\n\(digest)\n".utf8)
let signatureFile = file.appendingPathExtension("sig")
if args[1] == "sign" {
    let key = signingKey(create: false)
    guard try publicKey(key).derRepresentation == verifier.derRepresentation else { fail("Signing key mismatch.") }
    guard let der = SecKeyCreateSignature(key, .ecdsaSignatureMessageX962SHA256, message as CFData, nil)
        else { fail("Keychain signing failed.") }
    let signature = try P256.Signing.ECDSASignature(derRepresentation: der as Data)
    guard verifier.isValidSignature(signature, for: message) else { fail("Signature self-check failed.") }
    try signature.rawRepresentation.write(to: signatureFile, options: .withoutOverwriting)
}
let signature = try P256.Signing.ECDSASignature(rawRepresentation: Data(contentsOf: signatureFile))
guard verifier.isValidSignature(signature, for: message) else { fail("Invalid update signature.") }
print("Verified Windows update signature for \(name)")
