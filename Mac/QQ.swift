import Foundation
import AppKit

enum QQ {
    static let parent = fm.homeDirectoryForCurrentUser.appendingPathComponent("Library/Containers/com.tencent.qq/Data/Library/Application Support/QQ")
    static func accounts(_ paths:[String], under base: URL) -> Set<URL> {
        var live = Set<URL>()
        for file in paths where file.hasPrefix(base.path + "/") {
            let parts = file.dropFirst(base.path.count+1).split(separator:"/").map(String.init)
            guard parts.count == 3, parts[0] == "nt_qq" || parts[0].hasPrefix("nt_qq_"),
                  parts[1]=="nt_db", ["emoji.db","profile_info.db","settings.db","nt_msg.db"].contains(parts[2]) else { continue }
            let account = base.appendingPathComponent(parts[0],isDirectory:true)
            guard account.resolvingSymlinksInPath().path == account.path else { continue }
            live.insert(account)
        }
        return live
    }
    // Inspect open file names only for the running QQ app. Never open a database.
    static func active() -> Set<URL> {
        let pids = NSRunningApplication.runningApplications(withBundleIdentifier:"com.tencent.qq")
            .filter { !$0.isTerminated }.map { String($0.processIdentifier) }
        guard !pids.isEmpty else { return [] }
        let task = Process(), pipe = Pipe()
        task.executableURL = URL(fileURLWithPath:"/usr/sbin/lsof")
        task.arguments = ["-nP","-a","-p",pids.joined(separator:","),"-Fn"]
        task.standardOutput = pipe
        task.standardError = FileHandle.nullDevice
        do { try task.run() } catch { return [] }
        let data = pipe.fileHandleForReading.readDataToEndOfFile()
        task.waitUntilExit()
        let paths = String(decoding:data,as:UTF8.self).split(separator:"\n").filter{$0.first=="n"}.map { String($0.dropFirst()) }
        return accounts(paths,under:parent)
    }
    static func files(_ account: URL) -> [URL] {
        var paths = [URL]()
        for name in ["personal_emoji","personal-emoji"] {
            let root = account.appendingPathComponent("nt_data/Emoji/\(name)")
            for dir in [root.appendingPathComponent("Ori"),root] where dir.resolvingSymlinksInPath().path==dir.path {
                paths += (try? fm.contentsOfDirectory(at:dir,includingPropertiesForKeys:[.creationDateKey],options:.skipsHiddenFiles).filter(isRegular)) ?? []
            }
        }
        return newest(paths)
    }
    static func newest(_ files:[URL]) -> [URL] {
        var dates = [URL: Date]()
        for file in files {
            let info = try? file.resourceValues(forKeys:[.creationDateKey])
            dates[file] = info?.creationDate ?? Date.distantPast
        }
        return files.sorted { a,b in
            let first = dates[a]!, second = dates[b]!
            if first == second { return a.path < b.path }
            return first > second
        }
    }
}
