import AppKit
import CoreText

enum Skill {
    static func install(_ home: URL, bundle: URL, source: URL) throws {
        let dir = home.appendingPathComponent("skills/chat-stickers")
        let marker = dir.appendingPathComponent(".chat-stickers-mac")
        if fm.fileExists(atPath:dir.path) {
            guard (try? String(contentsOf:marker,encoding:.utf8)) == "v1\n" else { throw Problem.existing }
        } else {
            try fm.createDirectory(at:dir,withIntermediateDirectories:true)
            try "v1\n".write(to:marker,atomically:true,encoding:.utf8)
        }
        for name in ["pick.sh","SKILL.md"] {
            let data = try Data(contentsOf:source.appendingPathComponent(name))
            try data.write(to:dir.appendingPathComponent(name),options:.atomic)
        }
        try (bundle.path+"\n").write(to:dir.appendingPathComponent("app-path"),atomically:true,encoding:.utf8)
    }
    static func setup() throws {
        let custom = ProcessInfo.processInfo.environment["CODEX_HOME"]
        let home = custom.flatMap { $0.hasPrefix("/") ? URL(fileURLWithPath:$0) : nil }
            ?? fm.homeDirectoryForCurrentUser.appendingPathComponent(".codex")
        try install(home,bundle:Bundle.main.bundleURL,source:resources.appendingPathComponent("Skill"))
    }
}

// A single numbered sheet per batch. Names, paths and metadata stay out of the prompt.
func sheet(_ cards:[Card], _ root: URL) throws -> Data {
    let cols = min(cards.count,3), rows = (cards.count+cols-1)/cols
    let width = cols*360, height = rows*280
    guard let ctx = CGContext(data:nil,width:width,height:height,bitsPerComponent:8,bytesPerRow:0,
                              space:CGColorSpaceCreateDeviceRGB(),bitmapInfo:CGImageAlphaInfo.premultipliedLast.rawValue) else { throw Problem.invalid }
    ctx.setFillColor(CGColor(gray:1,alpha:1))
    ctx.fill(CGRect(x:0,y:0,width:width,height:height))
    for (i,c) in cards.enumerated() {
        let data = try Data(contentsOf:c.file(root))
        guard contentID(data)==c.id else { throw Problem.changed }
        let src = try imageSource(data)
        let count = CGImageSourceGetCount(src)
        let x = CGFloat((i%cols)*360), y = CGFloat(height-(i/cols+1)*280)
        ctx.setFillColor(CGColor(gray:0.15,alpha:1))
        let font = CTFontCreateWithName("Helvetica-Bold" as CFString,20,nil)
        let label = NSAttributedString(string:String(i+1),attributes:[.font:font])
        ctx.textPosition = CGPoint(x:x+8,y:y+254)
        CTLineDraw(CTLineCreateWithAttributedString(label),ctx)
        let n = min(count,6), across = n==1 ? 1 : min(n,3)
        let w = CGFloat(352)/CGFloat(across), h = CGFloat(246)/CGFloat(n>3 ? 2:1)
        for j in 0..<n {
            let image = try thumb(src,320,j*(count-1)/max(n-1,1))
            let scale = min((w-3)/CGFloat(image.width),(h-3)/CGFloat(image.height))
            let a = CGFloat(image.width)*scale, b = CGFloat(image.height)*scale
            ctx.draw(image,in:CGRect(x:x+4+w*CGFloat(j%across)+(w-a)/2,
                         y:y+248-h*CGFloat(j/across)-(b+h)/2,width:a,height:b))
        }
    }
    guard let image = ctx.makeImage() else { throw Problem.invalid }
    return try png(image)
}

func parseLabels(_ data: Data,_ cards:[Card]) throws -> [String:Label] {
    struct Response: Decodable { let items:[String] }
    let response = try decoder.decode(Response.self,from:data)
    var labels = [String:Label](), seen = Set<String>()
    for row in response.items {
        let cells = row.components(separatedBy:"|").map { String($0.trimmingCharacters(in:.whitespacesAndNewlines).prefix(128)) }
        guard cells.count>=6,let n=Int(cells[0]),n>0,n<=cards.count else { continue }
        let id=cards[n-1].id, k=cells.count-4
        guard seen.insert(id).inserted else { labels.removeValue(forKey:id);continue }
        guard cells.suffix(4).allSatisfy({!$0.isEmpty}) else { continue }
        labels[id] = Label(text:cells[1..<k].joined(separator:"|"),meaning:cells[k],emotions:cells[k+1],scenes:cells[k+2],tags:cells[k+3])
    }
    return labels
}
final class Job {
    let lock = NSLock()
    var cancelled = false
    var process: Process?
    func cancel() {
        lock.lock();defer { lock.unlock() }
        cancelled = true
        if let p=process,p.isRunning { p.terminate() }
    }
    static func cli() -> URL? {
        let paths = ["/Applications/Codex.app/Contents/Resources/codex",
            "/Applications/ChatGPT.app/Contents/Resources/codex",
            "/opt/homebrew/bin/codex","/usr/local/bin/codex"]
        let user = fm.homeDirectoryForCurrentUser.path
        return (paths + [user+"/Applications/Codex.app/Contents/Resources/codex",user+"/.local/bin/codex"])
            .first(where:{fm.isExecutableFile(atPath:$0)}).map { URL(fileURLWithPath:$0) }
    }
    private func run(_ exe:URL,_ args:[String],_ dir:URL) throws -> String {
        let p=Process(), log=dir.appendingPathComponent(UUID().uuidString)
        fm.createFile(atPath:log.path,contents:nil)
        let output = try FileHandle(forWritingTo:log)
        defer {try? output.close()}
        p.executableURL=exe;p.currentDirectoryURL=dir;p.arguments=args
        var env=ProcessInfo.processInfo.environment
        for key in ["OPENAI_API_KEY","OPENAI_BASE_URL","CODEX_API_KEY","OPENAI_ORG_ID","OPENAI_PROJECT_ID"] { env.removeValue(forKey:key) }
        env["PATH"]="/opt/homebrew/bin:/usr/local/bin:/usr/bin:/bin:/usr/sbin:/sbin"
        p.environment=env
        p.standardInput=FileHandle.nullDevice;p.standardOutput=output;p.standardError=output
        lock.lock()
        if cancelled { lock.unlock();throw Problem.cancelled }
        do { try p.run();process=p;lock.unlock() } catch { lock.unlock();throw error }
        let timer = DispatchWorkItem { [weak self] in self?.cancel() }
        DispatchQueue.global().asyncAfter(deadline:.now()+240,execute:timer)
        p.waitUntilExit();timer.cancel()
        lock.lock();process=nil;lock.unlock()
        guard p.terminationStatus==0 else { throw Problem.failed }
        return try String(contentsOf:log,encoding:.utf8)
    }
    func describe(_ cards:[Card],root: URL,exe: URL) throws -> [String:Label] {
        let dir=fm.temporaryDirectory.appendingPathComponent(UUID().uuidString,isDirectory:true)
        try fm.createDirectory(at:dir,withIntermediateDirectories:false,attributes:[.posixPermissions:0o700])
        defer {try? fm.removeItem(at:dir)}
        guard try run(exe,["login","status"],dir).localizedCaseInsensitiveContains("logged in using ChatGPT") else { throw Problem.login }
        try sheet(cards,root).write(to:dir.appendingPathComponent("sheet.png"))
        let rules = String(decoding:try encoder.encode(resources.appendingPathComponent("tag-prompt.txt").path),as:UTF8.self)
        var args = ["exec","--ignore-user-config","--ephemeral","--no-subagents","--no-read-memories","--web-search","disabled",
                    "--skip-git-repo-check","--sandbox","read-only","--effort","low","--color","never",
                    "-c","model_instructions_file="+rules,"-c","skills.include_instructions=false","-c","project_doc_max_bytes=0"]
        for flag in ["shell_tool","unified_exec","plugins","apps","hooks","image_generation","view_image","multi_agent_v2"] {
            args += ["--disable",flag]
        }
        let motion=cards.indices.filter{cards[$0].animated}.map{String($0+1)}.joined(separator:"、")
        args += ["--output-schema",resources.appendingPathComponent("tag-schema.json").path,"-o","out.json",
                 "-i","sheet.png","共\(cards.count)张，请按编号标注。"+(motion.isEmpty ? "" : motion+"号为动图。")]
        _ = try run(exe,args,dir)
        return try parseLabels(Data(contentsOf:dir.appendingPathComponent("out.json")),cards)
    }
}
