import Foundation

// The pointer is outside the plugin cache. Commit it only after opening the new copy.
struct Location {
    let base: URL
    var pointer: URL { base.appendingPathComponent("location.json") }
    static let name = "ChatStickers-Mac"
    static let marker = ".chat-stickers-mac-v1"
    func check(_ dir: URL) throws {
        guard dir.lastPathComponent == Self.name,
              dir.resolvingSymlinksInPath().standardizedFileURL.path == dir.path,
              isRegular(dir.appendingPathComponent(Self.marker)),
              try String(contentsOf:dir.appendingPathComponent(Self.marker),encoding:.utf8) == "1",
              fm.isWritableFile(atPath:dir.path) else { throw Problem.invalid }
        let images=dir.appendingPathComponent("library")
        guard try images.resourceValues(forKeys:[.isDirectoryKey]).isDirectory == true,
              images.resolvingSymlinksInPath().path == images.path else { throw Problem.invalid }
        for name in ["index.json","picker.json","reactions.json"] {
            let file=dir.appendingPathComponent(name)
            if fm.fileExists(atPath:file.path) && !isRegular(file) { throw Problem.invalid }
        }
    }
    func current() throws -> URL {
        guard fm.fileExists(atPath:pointer.path) else {return base}
        let path=try read(String.self,pointer)
        guard path.hasPrefix("/") else { throw Problem.invalid }
        let root=URL(fileURLWithPath:path,isDirectory:true)
        try check(root)
        return root
    }
    func destination(_ parent:URL, from source:URL) throws -> URL {
        let p=parent.resolvingSymlinksInPath().standardizedFileURL
        let dest=p.lastPathComponent == Self.name ? p : p.appendingPathComponent(Self.name,isDirectory:true)
        let path=dest.path.lowercased()+"/"
        for dir in [base,source] {
            let old=dir.resolvingSymlinksInPath().standardizedFileURL.path.lowercased()+"/"
            guard !path.hasPrefix(old),!old.hasPrefix(path) else {throw Problem.invalid}
        }
        if fm.fileExists(atPath:dest.path) {try check(dest)}
        return dest
    }
    func change(_ library:Library, to dest:URL, copy:Bool) throws -> Library {
        if dest.path == base.path {
            let original=try Library(base)
            if fm.fileExists(atPath:pointer.path) {try fm.removeItem(at:pointer)}
            return original
        }
        guard try destination(dest,from:library.root).path == dest.path else {throw Problem.invalid}
        if copy {
            let stage=dest.deletingLastPathComponent().appendingPathComponent(".stickers-"+UUID().uuidString)
            try fm.createDirectory(at:stage,withIntermediateDirectories:false,attributes:[.posixPermissions:0o700])
            defer {try? fm.removeItem(at:stage)}
            try fm.createDirectory(at:stage.appendingPathComponent("library"),withIntermediateDirectories:false)
            for card in library.index.cards {
                guard card.valid(library.root) else {throw Problem.changed}
                try fm.copyItem(at:card.file(library.root),to:card.file(stage))
                guard contentID(try Data(contentsOf:card.file(stage))) == card.id else {throw Problem.changed}
            }
            try write(library.index,stage.appendingPathComponent("index.json"))
            try write(library.prefs,stage.appendingPathComponent("picker.json"))
            let history=library.root.appendingPathComponent("reactions.json")
            if isRegular(history) {try fm.copyItem(at:history,to:stage.appendingPathComponent("reactions.json"))}
            try Data("1".utf8).write(to:stage.appendingPathComponent(Self.marker))
            try fm.moveItem(at:stage,to:dest)
        }
        try check(dest)
        let next=try Library(dest)
        try write(dest.path,pointer)
        return next
    }
}
