import AppKit
let args = Array(CommandLine.arguments.dropFirst())
if args.first=="--pick" {
    let result=pick(Array(args.dropFirst()), support, resources.appendingPathComponent("synonyms.txt"))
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
    let root=testing ? fm.temporaryDirectory.appendingPathComponent(UUID().uuidString) : support
    let lib=try Library(root)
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
