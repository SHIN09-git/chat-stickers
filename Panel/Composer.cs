using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Automation;

namespace ChatStickers;

internal static partial class Desktop {
#if !DEBUG
    delegate bool WindowVisitor(IntPtr window,IntPtr parameter);
    [DllImport("user32.dll")] static extern bool EnumWindows(WindowVisitor visitor,IntPtr parameter);
#endif
    // A tray or shortcut launch may have the shell in front. Only take an unambiguous
    // visible Codex window, and keep this exact handle for the lifetime of the popup.
    internal static IntPtr PasteTarget(IntPtr foreground){
        if(IsCodex(foreground))return foreground;
#if DEBUG
        return TestTarget;
#else
        var candidates=new HashSet<int>();
        foreach(var name in new[]{"ChatGPT","Codex"})
            foreach(var p in Process.GetProcessesByName(name))using(p)candidates.Add(p.Id);
        IntPtr only=IntPtr.Zero;
        bool complete=EnumWindows((window,_)=>{
            GetWindowThreadProcessId(window,out int pid);
            if(!candidates.Contains(pid)||Anchor.Client(window).IsEmpty||!IsCodex(window))return true;
            if(only!=IntPtr.Zero)return false;
            only=window;
            return true;
        },IntPtr.Zero);
        return complete?only:IntPtr.Zero;
#endif
    }

    // UI Automation runs off the dispatcher. Read editor identity and focus only.
    // No value, chat text, absolute click coordinates or keystrokes to navigate.
    internal static bool FocusComposer(IntPtr target,Func<bool> guard){
        try{
            if(!guard())return false;
            var root=AutomationElement.FromHandle(target);
#if DEBUG
            var condition=new PropertyCondition(AutomationElement.AutomationIdProperty,"ChatStickers.Composer");
#else
            var condition=new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Edit);
#endif
            AutomationElement? input=null;
            foreach(AutomationElement edit in root.FindAll(TreeScope.Descendants,condition)){
                var info=edit.Current;
#if !DEBUG
                if(!info.ClassName.Split(' ').Contains("ProseMirror",StringComparer.Ordinal))continue;
#endif
                if(!info.IsEnabled||!info.IsKeyboardFocusable||info.IsOffscreen||info.IsPassword||
                   info.BoundingRectangle.IsEmpty||info.BoundingRectangle.Width<10)continue;
                if(input!=null)return false;
                input=edit;
            }
            if(input==null||!guard())return false;
            if(!input.Current.HasKeyboardFocus)input.SetFocus();
            for(int i=0;i<12 && guard();i++){
                if(input.Current.HasKeyboardFocus)return guard();
                Thread.Sleep(20);
            }
        }catch(Exception){ /* The provider can disconnect on navigation or window close. */ }
        return false;
    }
}
