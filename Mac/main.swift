import AppKit
let args = Array(CommandLine.arguments.dropFirst())
if args.first=="--pick" {
    guard let selected=try? Location(base:support).current() else {
        if args == ["--pick","--status"] {print("off")}
        exit(0)
    }
    let result=pick(Array(args.dropFirst()), selected, resources.appendingPathComponent("synonyms.txt"))
    if !result.isEmpty {print(result)}
    exit(0)
}
let app=NSApplication.shared
let testing=args.count==3 && args[0]=="--test-render"
if !testing,let id=Bundle.main.bundleIdentifier,
   let other=NSRunningApplication.runningApplications(withBundleIdentifier:id).first(where:{$0.processIdentifier != ProcessInfo.processInfo.processIdentifier}) {
    other.activate(options:[.activateAllWindows]);exit(0)
}
app.setActivationPolicy(.regular)
do {
    let lib:Library
    let location=Location(base:support)
    if testing {lib=try Library(fm.temporaryDirectory.appendingPathComponent(UUID().uuidString))}
    else {
        do {lib=try Library(location.current())}
        catch {
            guard fm.fileExists(atPath:location.pointer.path) else {throw error}
            let warning=NSAlert()
            warning.messageText="无法打开自定义图库"
            warning.informativeText="请连接原磁盘后重试。也可以切回默认图库，两边的文件和各自的设置都会保留。"
            warning.addButton(withTitle:"退出");warning.addButton(withTitle:"恢复默认图库")
            guard warning.runModal() == .alertSecondButtonReturn else {exit(1)}
            let original=try Library(support)
            try fm.removeItem(at:location.pointer)
            lib=original
        }
    }
    let delegate=App(lib)
    if testing {
        let fixture=URL(fileURLWithPath:args[1]).appendingPathComponent("pack")
        let inputs=try ["ready.png","hop.gif","kiss.webp","melon.png","hug.png","fire.png","heart.png","clap.png","watch.png"].map{try Candidate(fixture.appendingPathComponent($0))}
        _=try lib.add(inputs,active:{[]})
        delegate.testShot=URL(fileURLWithPath:args[2])
        DispatchQueue.main.asyncAfter(deadline:.now()+30){exit(5)}
    }
    app.delegate=delegate
    withExtendedLifetime(delegate) {app.run()}
} catch {
    if testing {print(error);exit(6)}
    let alert=NSAlert()
    alert.messageText="无法读取表情库"
    alert.informativeText="请检查「~/Library/Application Support/ChatStickers」的文件和访问权限。已有数据不会被覆盖。"
    alert.runModal()
    exit(1)
}
