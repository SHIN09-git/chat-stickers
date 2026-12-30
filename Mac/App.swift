import AppKit
import WebKit
import ApplicationServices
import UniformTypeIdentifiers

final class Images: NSObject, WKURLSchemeHandler {
    var paths = [String:URL]()
    let cache = NSCache<NSString,NSData>()
    let work = DispatchQueue(label:"stickers.thumbnails",qos:.userInitiated)
    var active = Set<ObjectIdentifier>()
    override init() { super.init();cache.totalCostLimit=32*1024*1024 }
    func webView(_ webView: WKWebView, stop task: WKURLSchemeTask) {
        active.remove(ObjectIdentifier(task))
    }
    func webView(_ webView: WKWebView, start task: WKURLSchemeTask) {
        guard let url=task.request.url,let path=paths[url.lastPathComponent] else {
            task.didFailWithError(Problem.invalid);return
        }
        let id=ObjectIdentifier(task), key=url.lastPathComponent as NSString
        active.insert(id)
        let cached = url.host=="thumb" ? cache.object(forKey:key) as Data? : nil
        work.async {
            let rendered:(Data,String)? = autoreleasepool {
                if let data=cached {return (data,"image/png")}
                guard isRegular(path),let data=try? Data(contentsOf:path),contentID(data)==key as String else {return nil}
                if url.host=="original" { return (data,data.starts(with:[71,73,70]) ? "image/gif":"image/webp") }
                guard let out=try? png(thumb(imageSource(data),190)) else {return nil}
                self.cache.setObject(out as NSData,forKey:key,cost:out.count)
                return (out,"image/png")
            }
            DispatchQueue.main.async {
                guard self.active.remove(id) != nil else { return }
                guard let (data,type)=rendered else {task.didFailWithError(Problem.invalid);return}
                task.didReceive(URLResponse(url:url,mimeType:type,expectedContentLength:data.count,textEncodingName:nil))
                task.didReceive(data)
                task.didFinish()
            }
        }
    }
}

final class App: NSObject, NSApplicationDelegate, WKScriptMessageHandler, NSWindowDelegate {
    var library: Library
    let plugin=CommandLine.arguments.contains("--plugin")
    var switching=false
    let images=Images()
    let aliases=synonyms(resources.appendingPathComponent("synonyms.txt"))
    var window:NSWindow!
    var web:WKWebView!
    var status:NSStatusItem!
    var target:NSRunningApplication?
    var preview:[Candidate]?
    var source=""
    var busy=false
    var generation=0
    var messages=""
    var temp:URL?
    var job:Job?
    var queue=[String]()
    var finished=0
    var testShot:URL?
    var missing:[String] { library.index.cards.filter{$0.label==nil}.map(\.id) }
    init(_ lib:Library){library=lib}
    func applicationDidFinishLaunching(_ notification: Notification) {
        let config=WKWebViewConfiguration()
        config.websiteDataStore = .nonPersistent()
        config.userContentController.add(self,name:"panel")
        config.setURLSchemeHandler(images,forURLScheme:"sticker")
        web=WKWebView(frame:NSRect(x:0,y:0,width:530,height:510),configuration:config)
        window=NSWindow(contentRect:web.frame,styleMask:[.titled,.closable,.resizable,.miniaturizable],backing:.buffered,defer:false)
        window.title="表情库"
        window.contentView=web
        window.minSize=NSSize(width:500,height:425)
        window.isReleasedWhenClosed=false
        window.delegate=self
        window.center()
        status=NSStatusBar.system.statusItem(withLength:NSStatusItem.variableLength)
        status.button?.image=NSImage(systemSymbolName:"face.smiling",accessibilityDescription:"表情库")
        status.button?.target=self;status.button?.action=#selector(openPanel)
        let menu=NSMenu(),appMenu=NSMenu(),edit=NSMenu()
        let item=menu.addItem(withTitle:"表情库",action:nil,keyEquivalent:"")
        menu.setSubmenu(appMenu,for:item)
        appMenu.addItem(withTitle:"关闭窗口",action:#selector(NSWindow.performClose(_:)),keyEquivalent:"w")
        appMenu.addItem(withTitle:"退出表情库",action:#selector(NSApplication.terminate(_:)),keyEquivalent:"q")
        let editItem=menu.addItem(withTitle:"编辑",action:nil,keyEquivalent:"")
        menu.setSubmenu(edit,for:editItem)
        for (text,key,selector) in [("复制","c","copy:"),("粘贴","v","paste:"),("剪切","x","cut:"),("全选","a","selectAll:")] {
            edit.addItem(withTitle:text,action:Selector(selector),keyEquivalent:key)
        }
        NSApp.mainMenu=menu
        guard let html=try? String(contentsOf:resources.appendingPathComponent("Panel.html"),encoding:.utf8)
            else {exit(2)}
        web.loadHTMLString(html,baseURL:nil)
        if !plugin && testShot==nil && library.prefs.allowReplies {
            do { try Skill.setup() } catch { messages="选图技能安装失败，请检查 Codex 目录" }
        }
        openPanel()
    }
    func applicationShouldHandleReopen(_ sender:NSApplication,hasVisibleWindows flag:Bool)->Bool {
        openPanel();return true
    }
    @objc func openPanel() {
        let front=NSWorkspace.shared.frontmostApplication
        target=front?.bundleIdentifier=="com.openai.codex" ? front:nil
        NSApp.activate(ignoringOtherApps:true)
        window.makeKeyAndOrderFront(nil)
    }
    func applicationWillTerminate(_ notification:Notification) { job?.cancel();discard() }
    func windowWillClose(_ notification:Notification) { discard();render(reset:true) }
    func discard(){
        generation += 1
        preview=nil;busy=false
        if let dir=temp { try? fm.removeItem(at:dir);temp=nil }
    }
    func message(_ text:String) {
        messages=text
        let arg=try! JSONSerialization.data(withJSONObject:[text])
        web.evaluateJavaScript("document.getElementById('status').textContent="+String(decoding:arg,as:UTF8.self)+"[0];void 0")
    }
    func render(_ text:String?=nil, reset:Bool=false) {
        if let text=text {messages=text}
        func view(_ card:Card)->[String:Any] {
            ["id":card.id,"title":card.title,"words":card.words,"animated":card.animated]
        }
        let index=library.index
        images.paths.removeAll(keepingCapacity:true)
        for c in index.cards { images.paths[c.id]=c.file(library.root) }
        var data:[String:Any]=["cards":index.cards.map(view),"aliases":aliases,"recent":index.recent,"manual":index.manual,
            "plugin":plugin,"custom":library.root.path != support.path,"enabled":library.prefs.allowReplies,"missing":missing.count,"busy":job != nil,
            "paste":library.prefs.autoPaste,"source":source,"reset":reset,"status":messages.isEmpty ? "点一下复制表情，再按 ⌘V 粘贴" : messages]
        if let list=preview {
            for c in list { images.paths[c.card.id]=c.source }
            data["preview"]=list.map {view($0.card)}
        }
        guard let encoded=try? JSONSerialization.data(withJSONObject:data) else {return}
        web.evaluateJavaScript("update("+String(decoding:encoded,as:UTF8.self)+")")
    }
    func userContentController(_ userContentController:WKUserContentController,didReceive message:WKScriptMessage){
        guard message.frameInfo.isMainFrame,let args=message.body as? [String:Any],let op=args["op"] as? String else {return}
        let ids=args["ids"] as? [String] ?? []
        if testShot != nil { if op=="ready" {render();testRender()};return }
        if switching {return}
        if busy && !["disable","hide","quit"].contains(op) {self.message("正在读取表情，请稍候");return}
        do {
            switch op {
            case "ready":render()
            case "quit":NSApp.terminate(nil)
            case "hide":window.close()
            case "files","folder":selectFiles(op=="folder")
            case "clipboard":try clipboard()
            case "qq":openQQ()
            case "discard":discard();render("",reset:true)
            case "import":try commit(ids,tag:args["tag"] as? Bool == true)
            case "chooseHome","restoreHome": changeHome(op=="restoreHome")
            case "folderShow":NSWorkspace.shared.open(library.root.appendingPathComponent("library"))
            case "copy","use":
                if let c=library.index.cards.first(where:{$0.id==args["id"] as? String}){try use(c,copy:op=="copy")}
            case "order":
                let keys=library.index.cards.map(\.id)
                guard ids.isEmpty || (ids.count==keys.count && Set(ids)==Set(keys)) else {return}
                try library.update{$0.manual=ids}
                render("排序已保存",reset:true)
            case "delete":
                let restart=job != nil
                if restart {stop()}
                try library.remove(Set(ids))
                render("已将 \(ids.count) 张表情移到废纸篓"+(restart ? "，识别已暂停":""),reset:true)
            case "pastePref":
                var p=library.prefs
                if !p.autoPaste && !AXIsProcessTrusted(){
                    let alert=NSAlert()
                    alert.messageText="允许自动粘贴到 Codex？"
                    alert.informativeText="需要在「系统设置 → 隐私与安全性 → 辅助功能」里允许表情库。也可以继续使用 ⌘V 手动粘贴。"
                    alert.addButton(withTitle:"打开设置");alert.addButton(withTitle:"取消")
                    if alert.runModal() == .alertFirstButtonReturn {
                        NSWorkspace.shared.open(URL(string:"x-apple.systempreferences:com.apple.preference.security?Privacy_Accessibility")!)
                    }
                    return
                }
                p.autoPaste.toggle()
                try library.configure(p)
                render(p.autoPaste ? "从 Codex 点菜单栏笑脸打开，即可尝试自动粘贴":"已关闭自动粘贴")
            case "enable":
                guard !library.prefs.allowReplies else {return}
                if !plugin {try Skill.setup()}
                var p=library.prefs;p.allowReplies=true
                try library.configure(p)
                render("已开启，若聊天未生效请重启 Codex")
                enqueue(missing)
            case "disable":
                stop()
                var p=library.prefs;p.allowReplies=false
                try library.configure(p)
                render("已关闭主动回图，原有标签已保留")
            case "retry":enqueue(missing)
            default:break
            }
        }catch Problem.account {discard();render("无法确认 QQ 账号仍在使用，已取消导入",reset:true)}
        catch Problem.existing {render("已有同名技能，未覆盖。请先备份并移走旧版技能。")}
        catch {render("操作未完成，请检查文件和写入权限",reset:true)}
    }
    func applicationShouldTerminate(_ sender:NSApplication) -> NSApplication.TerminateReply {
        switching ? .terminateCancel : .terminateNow
    }
    func changeHome(_ restore:Bool) {
        guard job==nil,preview==nil else {message("请先完成导入或识别");return}
        let location=Location(base:support)
        var dest=support
        if !restore {
            let panel=NSOpenPanel()
            panel.canChooseDirectories=true;panel.canChooseFiles=false;panel.canCreateDirectories=true
            panel.prompt="选择位置"
            guard panel.runModal() == .OK,let parent=panel.url else {return}
            do {dest=try location.destination(parent,from:library.root)}
            catch {message("请另选位置，避免与当前图库嵌套或覆盖同名文件夹");return}
        }
        let copy = !restore && !fm.fileExists(atPath:dest.path)
        let alert=NSAlert()
        alert.messageText=copy ? "复制图库并切换？":"切换到已有图库？"
        alert.informativeText=dest.path+"\n\n"+(copy ? "将复制表情、标签、顺序和设置。保留原件，以后两边独立保存。":"使用该图库自己的内容和设置，不合并或删除当前图库。")
        alert.addButton(withTitle:copy ? "复制并切换":"切换");alert.addButton(withTitle:"取消")
        guard alert.runModal() == .alertFirstButtonReturn else {return}
        switching=true;message(copy ? "正在复制图库…":"正在切换图库…")
        let old=library, target=dest
        DispatchQueue.global(qos:.userInitiated).async {
            let result=Result {try location.change(old,to:target,copy:copy)}
            DispatchQueue.main.async {
                self.switching=false
                do {
                    self.library=try result.get()
                    self.images.cache.removeAllObjects()
                    self.render("已切换图库，原件已保留",reset:true)
                } catch {self.render("未切换，请检查磁盘空间和文件夹权限")}
            }
        }
    }
    func selectFiles(_ folder:Bool) {
        let panel=NSOpenPanel()
        panel.canChooseFiles = !folder;panel.canChooseDirectories=folder;panel.allowsMultipleSelection = !folder
        if !folder {panel.allowedContentTypes=[.png,.jpeg,.gif,.webP]}
        guard panel.runModal() == .OK else{return}
        if folder,let dir=panel.url {
            guard let paths=try? fm.contentsOfDirectory(at:dir,includingPropertiesForKeys:[.creationDateKey],options:.skipsHiddenFiles) else {message("无法读取所选文件夹");return}
            scan(QQ.newest(paths),title:"从文件夹导入")
        }else{scan(panel.urls,title:"导入表情")}
    }
    func clipboard() throws {
        let board=NSPasteboard.general
        if let urls=board.readObjects(forClasses:[NSURL.self],options:[.urlReadingFileURLsOnly:true]) as? [URL],!urls.isEmpty {
            scan(urls,title:"从剪贴板导入");return
        }
        var data:Data?
        for type in ["com.compuserve.gif","org.webmproject.webp","public.png","public.jpeg"] {
            if let raw=board.data(forType:NSPasteboard.PasteboardType(type)) {data=raw;break}
        }
        if data==nil,let tiff=board.data(forType:.tiff) {data=NSBitmapImageRep(data:tiff)?.representation(using:.png,properties:[:])}
        guard let bytes=data else {message("剪贴板中没有可导入的图片");return}
        let dir=fm.temporaryDirectory.appendingPathComponent(UUID().uuidString,isDirectory:true)
        try fm.createDirectory(at:dir,withIntermediateDirectories:false,attributes:[.posixPermissions:0o700])
        temp=dir
        let file=dir.appendingPathComponent("剪贴板表情")
        try bytes.write(to:file)
        scan([file],title:"从剪贴板导入")
    }
    func openQQ(){
        let accounts=QQ.active().sorted{$0.path<$1.path}
        guard var account=accounts.first else {message("未检测到正在使用的 QQ 账号，可从文件夹导入");return}
        if accounts.count>1 {
            let alert=NSAlert();alert.messageText="选择 QQ 账号目录"
            let list=NSPopUpButton(frame:NSRect(x:0,y:0,width:250,height:26))
            for (i,item) in accounts.enumerated(){list.addItem(withTitle:"QQ \(i+1) · …\(item.lastPathComponent.suffix(4))")}
            alert.accessoryView=list;alert.addButton(withTitle:"查看收藏");alert.addButton(withTitle:"取消")
            guard alert.runModal() == .alertFirstButtonReturn else {return}
            account=accounts[list.indexOfSelectedItem]
        }
        let files=QQ.files(account)
        if files.isEmpty {message("未找到可读取的 QQ 收藏原图，可从文件夹导入");return}
        scan(files,title:"从 QQ 导入",account:account)
    }
    func scan(_ files:[URL],title:String,account:URL?=nil){
        busy=true;message("正在读取表情…")
        let gen=generation,known=Set(library.index.cards.map(\.id))
        DispatchQueue.global(qos:.userInitiated).async {
            var seen=known, rows=[Candidate]()
            for url in files {
                if let c=autoreleasepool(invoking:{try? Candidate(url,account:account)}),seen.insert(c.card.id).inserted {rows.append(c)}
            }
            let found=rows
            DispatchQueue.main.async {
                guard gen==self.generation else{return}
                self.busy=false
                if let account=account,!QQ.active().contains(account) {self.discard();self.render("QQ 账号已切换",reset:true);return}
                if found.isEmpty {self.discard();self.render("未找到新表情，已跳过重复或无法读取的文件",reset:true);return}
                self.source=title;self.preview=found
                self.render("点击或拖动框选，按住 ⌘ 框选可反选",reset:true)
            }
        }
    }
    func commit(_ ids:[String],tag:Bool) throws {
        guard let preview=preview else {return}
        let keys=Set(ids)
        let chosen=preview.filter{keys.contains($0.card.id)}
        let n=try library.add(chosen,active:QQ.active)
        discard()
        render("导入了 \(n) 张表情"+(n<chosen.count ? "，已跳过变动的文件":""),reset:true)
        if tag && n>0 {enqueue(Array(library.index.cards.prefix(n)).map(\.id))}
    }
    func use(_ card:Card,copy:Bool)throws {
        let file=card.file(library.root)
        let bytes=try Data(contentsOf:file)
        guard contentID(bytes)==card.id else {throw Problem.changed}
        let paste=NSPasteboard.general
        let obj=NSPasteboardItem()
        obj.setString(file.absoluteString,forType:.fileURL)
        let type=["png":"public.png","jpg":"public.jpeg","gif":"com.compuserve.gif","webp":"org.webmproject.webp"][card.ext]!
        obj.setData(bytes,forType:NSPasteboard.PasteboardType(type))
        if !card.animated && card.ext != "png",let bitmap=NSBitmapImageRep(data:bytes),let data=bitmap.representation(using:.png,properties:[:]) {
            obj.setData(data,forType:.png)
        }
        paste.clearContents()
        guard paste.writeObjects([obj]) else {throw Problem.failed}
        let change=paste.changeCount
        try library.update{
            $0.recent=Array(([card.id]+$0.recent.filter{$0 != card.id}).prefix(32))
        }
        render("已复制，按 ⌘V 粘贴")
        guard !copy,let app=target,!app.isTerminated else {return}
        window.orderOut(nil);app.activate(options:[])
        guard library.prefs.autoPaste,AXIsProcessTrusted() else {return}
        DispatchQueue.main.asyncAfter(deadline:.now()+0.3) {
            guard NSWorkspace.shared.frontmostApplication==app,app.bundleIdentifier=="com.openai.codex",
                  paste.changeCount==change, self.library.prefs.autoPaste else {return}
            for down in [true,false] {
                let e=CGEvent(keyboardEventSource:nil,virtualKey:9,keyDown:down)
                e?.flags = .maskCommand;e?.postToPid(app.processIdentifier)
            }
        }
    }
    func stop(){job?.cancel();job=nil;queue=[];finished=0}
    func enqueue(_ keys:[String]){
        guard library.prefs.allowReplies else {return}
        for key in keys where !queue.contains(key){queue.append(key)}
        if job==nil && !queue.isEmpty {finished=0;nextBatch()}
    }
    func nextBatch(){
        guard library.prefs.allowReplies else {stop();return}
        guard let exe=Job.cli() else {stop();render("未找到 Codex，请安装 Codex 桌面版或命令行工具");return}
        let keys=Set(queue.prefix(9))
        let batch=library.index.cards.filter { keys.contains($0.id) && $0.label==nil }
        guard !batch.isEmpty else {let n=finished;stop();render("已识别 \(n) 张");return}
        let task=Job(),root=library.root
        job=task;render("Codex 识别中   \(finished) / \(finished+queue.count)")
        DispatchQueue.global(qos:.utility).async {
            let result=Result { try task.describe(batch,root:root,exe:exe) }
            DispatchQueue.main.async {
                guard self.job===task,self.library.prefs.allowReplies else{return}
                do {
                    let tags=try result.get()
                    guard !tags.isEmpty else {throw Problem.failed}
                    try self.library.update { index in
                        for i in index.cards.indices {
                            if let label=tags[index.cards[i].id] {index.cards[i].label=label}
                        }
                    }
                    self.queue.removeAll(where:keys.contains)
                    self.finished+=tags.count
                    self.nextBatch()
                } catch Problem.login {self.stop();self.render("请先用 ChatGPT 账号登录 Codex")}
                  catch {self.stop();self.render("识别未完成，请检查 Codex 登录和版本后补打标签")}
            }
        }
    }
    func testRender(){
        DispatchQueue.main.asyncAfter(deadline:.now()+2){
            self.web.evaluateJavaScript("(document.getElementById('more').click(),true) && document.getElementById('menu').innerText.includes('自定义图库文件夹') && document.querySelectorAll('.tile img').length>=3 && Array.from(document.querySelectorAll('.tile img')).slice(0,3).every(i=>i.naturalWidth>0) && !document.getElementById('replies').checked") { value,error in
                guard value as? Bool==true else {print("Image loading failed",error as Any);exit(3)}
                self.web.takeSnapshot(with:nil){ image,error in
                    guard let dest=self.testShot,let img=image,let cg=img.cgImage(forProposedRect:nil,context:nil,hints:nil),
                          let data=try? png(cg),(try? data.write(to:dest)) != nil else {exit(4)}
                    print("PASS: WKWebView, real thumbnails, default opt-out")
                    exit(0)
                }
            }
        }
    }
}
