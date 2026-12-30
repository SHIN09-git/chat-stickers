import Foundation
import CryptoKit
import ImageIO
import UniformTypeIdentifiers
import AppKit

let fm = FileManager.default
let support = fm.homeDirectoryForCurrentUser.appendingPathComponent("Library/Application Support/ChatStickers")
let resources = Bundle.main.resourceURL!
let decoder = JSONDecoder()
let encoder = JSONEncoder()
enum Problem: Error { case invalid, changed, account, unavailable, cancelled, failed, login, existing }

func read<T: Decodable>(_ type: T.Type, _ file: URL) throws -> T {
    try decoder.decode(type, from: Data(contentsOf: file))
}
func write<T: Encodable>(_ value: T, _ file: URL) throws {
    try encoder.encode(value).write(to: file, options: .atomic)
}
func isRegular(_ url: URL) -> Bool {
    guard let v = try? url.resourceValues(forKeys: [.isRegularFileKey, .isSymbolicLinkKey, .fileSizeKey]) else { return false }
    return v.isRegularFile == true && v.isSymbolicLink != true && (1...20*1024*1024).contains(v.fileSize ?? 0)
}
func contentID(_ data: Data) -> String {
    "u-" + SHA256.hash(data: data).prefix(8).map { String(format: "%02x", $0) }.joined()
}
func imageSource(_ data: Data) throws -> CGImageSource {
    guard data.count <= 20*1024*1024,
          let s = CGImageSourceCreateWithData(data as CFData, [kCGImageSourceShouldCache: false] as CFDictionary),
          let meta = CGImageSourceCopyPropertiesAtIndex(s, 0, nil) as? [CFString:Any],
          let w = meta[kCGImagePropertyPixelWidth] as? Int, let h = meta[kCGImagePropertyPixelHeight] as? Int,
          (1...16384).contains(w), (1...16384).contains(h), w*h <= 32000000 else { throw Problem.invalid }
    return s
}
func thumb(_ source: CGImageSource, _ side: Int, _ index: Int = 0) throws -> CGImage {
    let options: [CFString:Any] = [kCGImageSourceCreateThumbnailFromImageAlways: true,
        kCGImageSourceCreateThumbnailWithTransform: true, kCGImageSourceThumbnailMaxPixelSize: side]
    guard let image = CGImageSourceCreateThumbnailAtIndex(source, index, options as CFDictionary) else { throw Problem.invalid }
    return image
}
func png(_ image: CGImage) throws -> Data {
    guard let data = NSBitmapImageRep(cgImage: image).representation(using: .png, properties: [:]) else { throw Problem.invalid }
    return data
}
struct Label: Codable {
    let text, meaning, emotions, scenes, tags: String
    var search: String { [text, meaning, emotions, scenes, tags].joined(separator:" ") }
}
struct Card: Codable {
    let id, title, ext: String
    let animated: Bool
    var label: Label?
    var name: String { id + "." + ext }
    var words: String { "\(title) \(animated ? "动图 动画" : "") \(label?.search ?? "")".lowercased() }
    func file(_ root: URL) -> URL { root.appendingPathComponent("library").appendingPathComponent(name) }
    func valid(_ root: URL) -> Bool {
        id.range(of:"^u-[a-f0-9]{16}$",options:.regularExpression) != nil &&
        ["gif","png","webp","jpg"].contains(ext) && isRegular(file(root))
    }
}
struct Candidate {
    let card: Card
    let source: URL
    let account: URL?
    init(_ file: URL, account: URL? = nil) throws {
        guard isRegular(file) else { throw Problem.invalid }
        let data = try Data(contentsOf: file)
        let src = try imageSource(data)
        guard let type = CGImageSourceGetType(src) as String?,
              let ext = ["public.jpeg":"jpg","public.png":"png","com.compuserve.gif":"gif","org.webmproject.webp":"webp"][type] else { throw Problem.invalid }
        _ = try thumb(src, 32)
        let name = account == nil ? String(file.deletingPathExtension().lastPathComponent.prefix(90)) : "QQ 表情"
        card = Card(id:contentID(data),title:name,ext:ext,animated:CGImageSourceGetCount(src)>1)
        source = file
        self.account = account
    }
}

struct Index: Codable {
    var cards = [Card]()
    var recent = [String]()
    var manual = [String]()
}
struct Prefs: Codable {
    var allowReplies = false
    var autoPaste = false
}
final class Library {
    let root: URL
    var index = Index()
    var prefs: Prefs
    var indexFile: URL { root.appendingPathComponent("index.json") }
    var preferences: URL { root.appendingPathComponent("picker.json") }
    static func settings(_ root: URL) -> Prefs {
        (try? read(Prefs.self,root.appendingPathComponent("picker.json"))) ?? Prefs()
    }
    init(_ root: URL) throws {
        self.root = root
        prefs = Self.settings(root)
        try fm.createDirectory(at:root.appendingPathComponent("library"),withIntermediateDirectories:true,
                               attributes:[.posixPermissions:0o700])
        if fm.fileExists(atPath:indexFile.path) {
            index = try read(Index.self,indexFile)
            index.cards.removeAll { !$0.valid(root) }
        }
    }
    func configure(_ p: Prefs) throws {
        try write(p, preferences)
        prefs = p
    }
    func update(_ change: (inout Index)->Void) throws {
        var next = index
        change(&next)
        try write(next,indexFile)
        index = next
    }
    func add(_ input: [Candidate], active: () -> Set<URL>) throws -> Int {
        let accounts = input.contains { $0.account != nil } ? active() : []
        var seen = Set(index.cards.map(\.id))
        var added = [Card]()
        for item in input {
            if let account = item.account, !accounts.contains(account) { throw Problem.account }
            guard seen.insert(item.card.id).inserted else { continue }
            guard isRegular(item.source), let data = try? Data(contentsOf:item.source), contentID(data)==item.card.id else { continue }
            try data.write(to:item.card.file(root),options:.atomic)
            added.append(item.card)
        }
        try update {
            $0.cards.insert(contentsOf:added,at:0)
            if !$0.manual.isEmpty { $0.manual.insert(contentsOf:added.map(\.id),at:0) }
        }
        return added.count
    }
    func remove(_ ids: Set<String>) throws {
        var gone = Set<String>()
        for card in index.cards where ids.contains(card.id) {
            do {
                try fm.trashItem(at:card.file(root),resultingItemURL:nil)
                gone.insert(card.id)
            } catch { continue }
        }
        try update {
            $0.cards.removeAll { gone.contains($0.id) }
            $0.recent.removeAll(where:gone.contains)
            $0.manual.removeAll(where:gone.contains)
        }
        if gone.count != ids.count { throw Problem.failed }
    }
}

func synonyms(_ file: URL) -> [String:[String]] {
    var result = [String:[String]]()
    for line in ((try? String(contentsOf:file,encoding:.utf8)) ?? "").split(separator:"\n") {
        let words = line.split(separator:" ").map(String.init)
        for w in words { result[w] = words.filter { $0 != w } }
    }
    return result
}

// The chat entry point checks consent before opening the local collection.
func pick(_ args: [String], _ root: URL, _ aliases: URL) -> String {
    let on = Library.settings(root).allowReplies
    if args == ["--status"] { return on ? "on" : "off" }
    guard on, let index = try? read(Index.self,root.appendingPathComponent("index.json")) else { return "" }
    let history = root.appendingPathComponent("reactions.json")
    let recent = (try? read([String].self,history)) ?? []
    let cards = index.cards.filter { $0.label != nil && $0.valid(root) }
    if args.first == "--suggest" {
        let terms = Set(args.dropFirst().joined(separator:" ").lowercased().split(separator:" ").map(String.init))
        let groups = synonyms(aliases)
        var hits = [(Int, Card)]()
        for c in cards {
            let s = c.words
            var score = 0
            for t in terms {
                if s.contains(t) { score += 4 }
                else if groups[t]?.contains(where:{s.contains($0)}) == true { score += 2 }
            }
            if score>0 { hits.append((score + (recent.contains(c.id) ? 0:1), c)) }
        }
        return hits.sorted { $0.0 > $1.0 }.prefix(3).map { pair in
            let c = pair.1, l = c.label!
            return "\(c.id) \(l.text.prefix(14)) \(l.meaning.prefix(24))\(c.animated ? " 动" : "")"
        }.joined(separator:"\n")
    }
    let matches = args.compactMap { key in cards.first { $0.id == key } }
    guard let card = matches.first(where:{!recent.contains($0.id)}) ?? matches.first else { return "" }
    let file = card.file(root)
    guard let bytes = try? Data(contentsOf:file),contentID(bytes)==card.id,Library.settings(root).allowReplies else { return "" }
    try? write(Array(([card.id]+recent.filter{$0 != card.id}).prefix(6)),history)
    var safe = CharacterSet.urlPathAllowed
    safe.remove(charactersIn:"()#%?[]")
    guard let path = file.path.addingPercentEncoding(withAllowedCharacters:safe) else { return "" }
    return "![表情](\(path))"
}
