import Foundation
import AppKit
let temp = fm.temporaryDirectory.appendingPathComponent(UUID().uuidString,isDirectory:true)
let root = temp.appendingPathComponent("测试 Mac (1)",isDirectory:true)
let fixtures = URL(fileURLWithPath:CommandLine.arguments[1])
let aliases = fixtures.appendingPathComponent("synonyms.txt")
let lib = try Library(root)
defer { try? fm.removeItem(at:temp) }
let cards = try ["ready.png","hop.gif","kiss.webp"].map { try Candidate(fixtures.appendingPathComponent("pack/"+$0)) }
precondition(cards[1].card.animated && cards[2].card.ext=="webp")
print("WebP animated",cards[2].card.animated)
let count = try lib.add(cards + cards,active:{[]})
precondition(count==3)
for item in cards {
    let a = try Data(contentsOf:item.source), b = try Data(contentsOf:item.card.file(root))
    precondition(a==b)
}
let key = cards[0].card.id
let tag = Label(text:"笑",meaning:"哈哈",emotions:"开心",scenes:"休息",tags:"鼓掌")
try lib.update { $0.cards[0].label=tag }
precondition(pick([key],root,aliases).isEmpty && pick(["--status"],root,aliases)=="off")
try lib.configure(Prefs(allowReplies:true))
precondition(pick(["--suggest","拍手"],root,aliases).contains(key))
precondition(pick([cards[1].card.id],root,aliases).isEmpty)
precondition(pick([key],root,aliases).contains("%20Mac%20%281%29"))
try lib.configure(Prefs())
precondition(pick([key],root,aliases).isEmpty)
let dataDir = temp.appendingPathComponent("QQ",isDirectory:true)
let qq = dataDir.appendingPathComponent("nt_qq_test",isDirectory:true)
let ori = qq.appendingPathComponent("nt_data/Emoji/personal-emoji/Ori",isDirectory:true)
try fm.createDirectory(at:ori,withIntermediateDirectories:true)
let sample = ori.appendingPathComponent("example.dat")
try fm.copyItem(at:cards[1].source,to:sample)
let accounts = QQ.accounts([qq.path+"/nt_db/emoji.db",dataDir.path+"/nt_qq_other/nt_data/Emoji/file"],under:dataDir)
precondition(accounts == [qq] && QQ.files(qq).count==1)
let candidate = try Candidate(sample,account:qq)
do { _ = try lib.add([candidate], active:{[]}); fatalError("logout") } catch Problem.account {}
let batch=cards.map(\.card)
let contact=try sheet(batch,root)
let parsed=try parseLabels(Data(#"{"items":["1|ok|收到|开心|有消息|同意","3||跳跃|激动|庆祝|鼓掌"]}"#.utf8),batch)
precondition(contact.count>100 && parsed.count==2 && parsed[key]?.text=="ok")
let mockHome=temp.appendingPathComponent("test-home")
let src=URL(fileURLWithPath:fm.currentDirectoryPath).appendingPathComponent("Mac/Skill")
try Skill.install(mockHome,bundle:temp,source:src)
try Skill.install(mockHome,bundle:temp,source:src)
precondition(fm.fileExists(atPath:mockHome.appendingPathComponent("skills/chat-stickers/SKILL.md").path))
print("PASS: macOS import, animation, deduplication, opt-in, suggestions, QQ session guard")
