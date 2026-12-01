#nullable enable
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace SmallSharp.Desktop;

public partial class CounterApp : SmalltalkMVUAppBase
{

    public override object? Init()
    {
        return SmallSharpRuntime.Dict((new SmallSharpSymbol("count"), 0), (new SmallSharpSymbol("step"), 1));
    }

    public override object? UpdateModel(object? msg, object? model)
    {
        object? count = null;
        object? step = null;
        count = SmallSharpRuntime.At(model, new SmallSharpSymbol("count"));
        step = SmallSharpRuntime.At(model, new SmallSharpSymbol("step"));
        if (SmallSharpRuntime.Bool(SmallSharpRuntime.Eq(msg, new SmallSharpSymbol("increment"))))
        {
            return SmallSharpRuntime.AtPutImmutable(model, new SmallSharpSymbol("count"), SmallSharpRuntime.Add(count, step));
        }
        if (SmallSharpRuntime.Bool(SmallSharpRuntime.Eq(msg, new SmallSharpSymbol("decrement"))))
        {
            return SmallSharpRuntime.AtPutImmutable(model, new SmallSharpSymbol("count"), SmallSharpRuntime.Sub(count, step));
        }
        return model;
    }

    public override object? ViewDispatch(object? model, object? dispatch)
    {
        return ((Func<object?>)(() => { object? _r1 = new SmallSharpWidget("VerticalStack"); _ = SmallSharpRuntime.WidgetProp(_r1, "text", SmallSharpRuntime.AsString(SmallSharpRuntime.At(model, new SmallSharpSymbol("count")))); _ = SmallSharpRuntime.WidgetProp(_r1, "spacing", 16); _ = SmallSharpRuntime.WidgetProp(_r1, "padding", 24); _ = SmallSharpRuntime.WidgetProp(_r1, "onTap", (Func<object?>)(() => { return SmallSharpRuntime.CallBlock(dispatch, new SmallSharpSymbol("decrement")); })); _ = SmallSharpRuntime.WidgetAdd(_r1, ((Func<object?>)(() => { object? _r2 = new SmallSharpWidget("Label"); _ = SmallSharpRuntime.WidgetProp(_r2, "text", SmallSharpRuntime.Concat("Count: ", SmallSharpRuntime.AsString(SmallSharpRuntime.At(model, new SmallSharpSymbol("count"))))); _ = SmallSharpRuntime.WidgetProp(_r2, "fontSize", 28); _ = SmallSharpRuntime.WidgetFlag(_r2, "bold"); return _r2; }))()); _ = SmallSharpRuntime.WidgetAdd(_r1, ((Func<object?>)(() => { object? _r3 = new SmallSharpWidget("HorizontalStack"); _ = SmallSharpRuntime.WidgetProp(_r3, "spacing", 20); _ = SmallSharpRuntime.WidgetAdd(_r3, ((Func<object?>)(() => { object? _r4 = new SmallSharpWidget("Button"); _ = SmallSharpRuntime.WidgetProp(_r4, "text", "-"); _ = SmallSharpRuntime.WidgetProp(_r4, "onTap", (Func<object?>)(() => { return SmallSharpRuntime.CallBlock(dispatch, new SmallSharpSymbol("decrement")); })); return _r4; }))()); _ = SmallSharpRuntime.WidgetAdd(_r3, ((Func<object?>)(() => { object? _r5 = new SmallSharpWidget("Button"); _ = SmallSharpRuntime.WidgetProp(_r5, "text", "+"); _ = SmallSharpRuntime.WidgetProp(_r5, "onTap", (Func<object?>)(() => { return SmallSharpRuntime.CallBlock(dispatch, new SmallSharpSymbol("increment")); })); return _r5; }))()); return _r3; }))()); return _r1; }))();
    }
}

public partial class TodoApp : SmalltalkMVUAppBase
{

    public override object? Init()
    {
        return SmallSharpRuntime.Dict((new SmallSharpSymbol("items"), new List<object?> { "Design SmallSharp AST", "Extract Native Project", "Ship Zero-Bridge App" }));
    }

    public override object? UpdateModel(object? msg, object? model)
    {
        object? items = null;
        items = SmallSharpRuntime.At(model, new SmallSharpSymbol("items"));
        return SmallSharpRuntime.Match(msg, (new SmallSharpSymbol("addSample"), (Func<object?>)(() => { return SmallSharpRuntime.AtPutImmutable(model, new SmallSharpSymbol("items"), SmallSharpRuntime.AddImmutable(items, "New Task Item")); })), (new SmallSharpSymbol("removeLast"), (Func<object?>)(() => { return SmallSharpRuntime.AtPutImmutable(model, new SmallSharpSymbol("items"), SmallSharpRuntime.RemoveAtImmutable(items, SmallSharpRuntime.Size(items))); })), (new SmallSharpSymbol("_"), (Func<object?>)(() => { return model; })));
    }

    public override object? ViewDispatch(object? model, object? dispatch)
    {
        return ((Func<object?>)(() => { object? _r1 = new SmallSharpWidget("VerticalStack"); _ = SmallSharpRuntime.WidgetProp(_r1, "spacing", 14); _ = SmallSharpRuntime.WidgetProp(_r1, "padding", 20); _ = SmallSharpRuntime.WidgetAdd(_r1, ((Func<object?>)(() => { object? _r2 = new SmallSharpWidget("Label"); _ = SmallSharpRuntime.WidgetProp(_r2, "text", "SmallSharp Todo List"); _ = SmallSharpRuntime.WidgetProp(_r2, "fontSize", 24); return SmallSharpRuntime.WidgetFlag(_r2, "bold"); }))()); _ = SmallSharpRuntime.WidgetAdd(_r1, ((Func<object?>)(() => { object? _r3 = new SmallSharpWidget("HorizontalStack"); _ = SmallSharpRuntime.WidgetProp(_r3, "spacing", 10); _ = SmallSharpRuntime.WidgetAdd(_r3, ((Func<object?>)(() => { object? _r4 = new SmallSharpWidget("Button"); _ = SmallSharpRuntime.WidgetProp(_r4, "text", "+ Add Task"); return SmallSharpRuntime.WidgetProp(_r4, "onTap", (Func<object?>)(() => { return SmallSharpRuntime.CallBlock(dispatch, new SmallSharpSymbol("addSample")); })); }))()); _ = SmallSharpRuntime.WidgetAdd(_r3, ((Func<object?>)(() => { object? _r5 = new SmallSharpWidget("Button"); _ = SmallSharpRuntime.WidgetProp(_r5, "text", "Remove Last"); return SmallSharpRuntime.WidgetProp(_r5, "onTap", (Func<object?>)(() => { return SmallSharpRuntime.CallBlock(dispatch, new SmallSharpSymbol("removeLast")); })); }))()); return _r3; }))()); _ = SmallSharpRuntime.WidgetAdd(_r1, ((Func<object?>)(() => { object? _r6 = new SmallSharpWidget("ListView"); _ = SmallSharpRuntime.WidgetProp(_r6, "items", SmallSharpRuntime.At(model, new SmallSharpSymbol("items"))); return SmallSharpRuntime.WidgetProp(_r6, "spacing", 8); }))()); return _r1; }))();
    }
}

public partial class CheckoutService : SmalltalkDynamicObject
{
    public object? lastTotal { get; set; }
    public object? lastSyncReceipt { get; set; }

    public virtual object? ProcessOrderAmountTaxRateUserId(object? amount, object? rate, object? uid)
    {
        object? total = null;
        object? syncEngine = null;
        total = Math.Round((double)SmallSharpRuntime.Double(amount) * (1.0 + (double)SmallSharpRuntime.Double(rate)), 2);
        this.lastTotal = total;
        syncEngine = new OfflineSyncEngine();
        this.lastSyncReceipt = SmalltalkClrRuntime.SendDynamic(syncEngine, "EnqueueRecord", uid, "{\"status\":\"paid\"}");
        return this.lastSyncReceipt;
    }
}

public partial class MyCounterApp : CounterApp
{

    public override object? ViewDispatch(object? model, object? dispatch)
    {
        return ((Func<object?>)(() => { object? _r1 = base.ViewDispatch(model, dispatch); _ = SmallSharpRuntime.WidgetProp(_r1, "backgroundColor", new SmallSharpSymbol("blue")); return _r1; }))();
    }
}

public partial class AsyncDemoApp : SmalltalkMVUAppBase
{

    public override object? Init()
    {
        return SmallSharpRuntime.Dict((new SmallSharpSymbol("status"), "Idle"), (new SmallSharpSymbol("ticks"), 0), (new SmallSharpSymbol("response"), "Click Start Timer or Fetch HTTP"));
    }

    public override object? UpdateModel(object? msg, object? model)
    {
        object? rawType = null;
        object? msgType = null;
        rawType = SmallSharpRuntime.At(msg, new SmallSharpSymbol("type"));
        msgType = (SmallSharpRuntime.Bool(SmallSharpRuntime.Eq(rawType, null)) ? SmallSharpRuntime.CallBlock((Func<object?>)(() => { return msg; })) : SmallSharpRuntime.CallBlock((Func<object?>)(() => { return rawType; })));
        return SmallSharpRuntime.Match(msgType, (new SmallSharpSymbol("startTimer"), (Func<object?>)(() => { return SmallSharpRuntime.WithCmd(SmallSharpRuntime.AtPutImmutable(model, new SmallSharpSymbol("status"), "Timer running (800ms)..."), SmallSharpCmd.Delay(800, new SmallSharpSymbol("timerDone"), new SmallSharpSymbol("timer"))); })), (new SmallSharpSymbol("timerDone"), (Func<object?>)(() => { return SmallSharpRuntime.AtPutImmutable(SmallSharpRuntime.AtPutImmutable(model, new SmallSharpSymbol("status"), "Timer completed"), new SmallSharpSymbol("ticks"), SmallSharpRuntime.Add(SmallSharpRuntime.At(model, new SmallSharpSymbol("ticks")), 1)); })), (new SmallSharpSymbol("fetchHttp"), (Func<object?>)(() => { return SmallSharpRuntime.WithCmd(SmallSharpRuntime.AtPutImmutable(model, new SmallSharpSymbol("status"), "Fetching https://httpbin.org/uuid ..."), SmallSharpRuntime.TaskToCmd(SmallSharpHttp.Get("https://httpbin.org/uuid"), new SmallSharpSymbol("fetchHttp"), (Func<object?, object?>)((object? body) => { return SmallSharpRuntime.Dict((new SmallSharpSymbol("type"), new SmallSharpSymbol("httpLoaded")), (new SmallSharpSymbol("payload"), body)); }), (Func<object?, object?>)((object? err) => { return SmallSharpRuntime.Dict((new SmallSharpSymbol("type"), new SmallSharpSymbol("httpFailed")), (new SmallSharpSymbol("error"), err)); }))); })), (new SmallSharpSymbol("httpLoaded"), (Func<object?>)(() => { return SmallSharpRuntime.AtPutImmutable(SmallSharpRuntime.AtPutImmutable(model, new SmallSharpSymbol("status"), "HTTP Loaded"), new SmallSharpSymbol("response"), SmallSharpRuntime.At(msg, new SmallSharpSymbol("payload"))); })), (new SmallSharpSymbol("httpFailed"), (Func<object?>)(() => { return SmallSharpRuntime.AtPutImmutable(SmallSharpRuntime.AtPutImmutable(model, new SmallSharpSymbol("status"), "HTTP Error"), new SmallSharpSymbol("response"), SmallSharpRuntime.At(msg, new SmallSharpSymbol("error"))); })), (new SmallSharpSymbol("cancelAll"), (Func<object?>)(() => { return SmallSharpRuntime.WithCmd(SmallSharpRuntime.AtPutImmutable(model, new SmallSharpSymbol("status"), "Cancelled in-flight commands"), SmallSharpCmd.Batch(new List<object?> { SmallSharpCmd.Cancel(new SmallSharpSymbol("timer")), SmallSharpCmd.Cancel(new SmallSharpSymbol("fetchHttp")) })); })), (new SmallSharpSymbol("_"), (Func<object?>)(() => { return model; })));
    }

    public override object? ViewDispatch(object? model, object? dispatch)
    {
        return ((Func<object?>)(() => { object? _r1 = new SmallSharpWidget("VerticalStack"); _ = SmallSharpRuntime.WidgetProp(_r1, "spacing", 14); _ = SmallSharpRuntime.WidgetProp(_r1, "padding", 20); _ = SmallSharpRuntime.WidgetAdd(_r1, ((Func<object?>)(() => { object? _r2 = new SmallSharpWidget("Label"); _ = SmallSharpRuntime.WidgetProp(_r2, "text", "SmallSharp Async MVU Demo"); _ = SmallSharpRuntime.WidgetProp(_r2, "fontSize", 24); return SmallSharpRuntime.WidgetFlag(_r2, "bold"); }))()); _ = SmallSharpRuntime.WidgetAdd(_r1, ((Func<object?>)(() => { object? _r3 = new SmallSharpWidget("Label"); _ = SmallSharpRuntime.WidgetProp(_r3, "text", SmallSharpRuntime.Concat("Status: ", SmallSharpRuntime.AsString(SmallSharpRuntime.At(model, new SmallSharpSymbol("status"))))); return SmallSharpRuntime.WidgetProp(_r3, "fontSize", 16); }))()); _ = SmallSharpRuntime.WidgetAdd(_r1, ((Func<object?>)(() => { object? _r4 = new SmallSharpWidget("Label"); _ = SmallSharpRuntime.WidgetProp(_r4, "text", SmallSharpRuntime.Concat("Completed Timers: ", SmallSharpRuntime.AsString(SmallSharpRuntime.At(model, new SmallSharpSymbol("ticks"))))); return SmallSharpRuntime.WidgetProp(_r4, "fontSize", 16); }))()); _ = SmallSharpRuntime.WidgetAdd(_r1, ((Func<object?>)(() => { object? _r5 = new SmallSharpWidget("Label"); _ = SmallSharpRuntime.WidgetProp(_r5, "text", SmallSharpRuntime.Concat("Response: ", SmallSharpRuntime.AsString(SmallSharpRuntime.At(model, new SmallSharpSymbol("response"))))); return SmallSharpRuntime.WidgetProp(_r5, "fontSize", 14); }))()); _ = SmallSharpRuntime.WidgetAdd(_r1, ((Func<object?>)(() => { object? _r6 = new SmallSharpWidget("HorizontalStack"); _ = SmallSharpRuntime.WidgetProp(_r6, "spacing", 10); _ = SmallSharpRuntime.WidgetAdd(_r6, ((Func<object?>)(() => { object? _r7 = new SmallSharpWidget("Button"); _ = SmallSharpRuntime.WidgetProp(_r7, "text", "Start Timer (800ms)"); return SmallSharpRuntime.WidgetProp(_r7, "onTap", (Func<object?>)(() => { return SmallSharpRuntime.CallBlock(dispatch, new SmallSharpSymbol("startTimer")); })); }))()); _ = SmallSharpRuntime.WidgetAdd(_r6, ((Func<object?>)(() => { object? _r8 = new SmallSharpWidget("Button"); _ = SmallSharpRuntime.WidgetProp(_r8, "text", "Fetch HTTP"); return SmallSharpRuntime.WidgetProp(_r8, "onTap", (Func<object?>)(() => { return SmallSharpRuntime.CallBlock(dispatch, new SmallSharpSymbol("fetchHttp")); })); }))()); _ = SmallSharpRuntime.WidgetAdd(_r6, ((Func<object?>)(() => { object? _r9 = new SmallSharpWidget("Button"); _ = SmallSharpRuntime.WidgetProp(_r9, "text", "Cancel Active"); return SmallSharpRuntime.WidgetProp(_r9, "onTap", (Func<object?>)(() => { return SmallSharpRuntime.CallBlock(dispatch, new SmallSharpSymbol("cancelAll")); })); }))()); return _r6; }))()); return _r1; }))();
    }
}

public partial class AsyncTimerApp : SmalltalkMVUAppBase
{

    public override object? Init()
    {
        return SmallSharpRuntime.Dict((new SmallSharpSymbol("running"), false), (new SmallSharpSymbol("seconds"), 0), (new SmallSharpSymbol("banner"), "Ready"), (new SmallSharpSymbol("result"), "None"));
    }

    public override object? Subscriptions(object? model)
    {
        if (SmallSharpRuntime.Bool(SmallSharpRuntime.At(model, new SmallSharpSymbol("running"))))
        {
            return SmallSharpSub.Every(new SmallSharpSymbol("clock"), 1000, new SmallSharpSymbol("tick"));
        }
        return SmallSharpSub.None;
    }

    public override object? UpdateModel(object? msg, object? model)
    {
        object? rawType = null;
        object? msgType = null;
        rawType = SmallSharpRuntime.At(msg, new SmallSharpSymbol("type"));
        msgType = (SmallSharpRuntime.Bool(SmallSharpRuntime.Eq(rawType, null)) ? SmallSharpRuntime.CallBlock((Func<object?>)(() => { return msg; })) : SmallSharpRuntime.CallBlock((Func<object?>)(() => { return rawType; })));
        return SmallSharpRuntime.Match(msgType, (new SmallSharpSymbol("toggle"), (Func<object?>)(() => { object? nextRunning = null; nextRunning = (SmallSharpRuntime.Bool(SmallSharpRuntime.At(model, new SmallSharpSymbol("running"))) ? SmallSharpRuntime.CallBlock((Func<object?>)(() => { return false; })) : SmallSharpRuntime.CallBlock((Func<object?>)(() => { return true; }))); return SmallSharpRuntime.AtPutImmutable(SmallSharpRuntime.AtPutImmutable(model, new SmallSharpSymbol("running"), nextRunning), new SmallSharpSymbol("banner"), (SmallSharpRuntime.Bool(nextRunning) ? SmallSharpRuntime.CallBlock((Func<object?>)(() => { return "Timer running"; })) : SmallSharpRuntime.CallBlock((Func<object?>)(() => { return "Timer paused"; })))); })), (new SmallSharpSymbol("tick"), (Func<object?>)(() => { return SmallSharpRuntime.AtPutImmutable(model, new SmallSharpSymbol("seconds"), SmallSharpRuntime.Add(SmallSharpRuntime.At(model, new SmallSharpSymbol("seconds")), 1)); })), (new SmallSharpSymbol("runJob"), (Func<object?>)(() => { return SmallSharpRuntime.WithCmd(SmallSharpRuntime.AtPutImmutable(model, new SmallSharpSymbol("banner"), "Computing in background..."), SmallSharpCmd.Run((Func<object?>)(() => { return SmallSharpRuntime.Mul(SmallSharpRuntime.Add(100, 25), 4); }), (Func<object?, object?>)((object? val) => { return SmallSharpRuntime.Dict((new SmallSharpSymbol("type"), new SmallSharpSymbol("jobDone")), (new SmallSharpSymbol("value"), val)); }), (Func<object?, object?>)((object? err) => { return SmallSharpRuntime.Dict((new SmallSharpSymbol("type"), new SmallSharpSymbol("jobFailed")), (new SmallSharpSymbol("error"), err)); }), new SmallSharpSymbol("compute"))); })), (new SmallSharpSymbol("jobDone"), (Func<object?>)(() => { return SmallSharpRuntime.WithCmd(SmallSharpRuntime.AtPutImmutable(SmallSharpRuntime.AtPutImmutable(model, new SmallSharpSymbol("result"), SmallSharpRuntime.AsString(SmallSharpRuntime.At(msg, new SmallSharpSymbol("value")))), new SmallSharpSymbol("banner"), "Background job finished"), SmallSharpCmd.Delay(1200, new SmallSharpSymbol("clearBanner"))); })), (new SmallSharpSymbol("jobFailed"), (Func<object?>)(() => { return SmallSharpRuntime.AtPutImmutable(SmallSharpRuntime.AtPutImmutable(model, new SmallSharpSymbol("result"), SmallSharpRuntime.AsString(SmallSharpRuntime.At(msg, new SmallSharpSymbol("error")))), new SmallSharpSymbol("banner"), "Background job failed"); })), (new SmallSharpSymbol("cancelJob"), (Func<object?>)(() => { return SmallSharpRuntime.WithCmd(SmallSharpRuntime.AtPutImmutable(model, new SmallSharpSymbol("banner"), "Cancelled background job"), SmallSharpCmd.Batch(new List<object?> { SmallSharpCmd.Cancel(new SmallSharpSymbol("compute")), SmallSharpCmd.Delay(600, new SmallSharpSymbol("clearBanner")) })); })), (new SmallSharpSymbol("clearBanner"), (Func<object?>)(() => { return SmallSharpRuntime.AtPutImmutable(model, new SmallSharpSymbol("banner"), "Ready"); })), (new SmallSharpSymbol("_"), (Func<object?>)(() => { return model; })));
    }

    public override object? ViewDispatch(object? model, object? dispatch)
    {
        return ((Func<object?>)(() => { object? _r1 = new SmallSharpWidget("VerticalStack"); _ = SmallSharpRuntime.WidgetProp(_r1, "spacing", 14); _ = SmallSharpRuntime.WidgetProp(_r1, "padding", 20); _ = SmallSharpRuntime.WidgetAdd(_r1, ((Func<object?>)(() => { object? _r2 = new SmallSharpWidget("Label"); _ = SmallSharpRuntime.WidgetProp(_r2, "text", "SmallSharp Multitasking (Cmd + Sub)"); _ = SmallSharpRuntime.WidgetProp(_r2, "fontSize", 22); return SmallSharpRuntime.WidgetFlag(_r2, "bold"); }))()); _ = SmallSharpRuntime.WidgetAdd(_r1, ((Func<object?>)(() => { object? _r3 = new SmallSharpWidget("Label"); _ = SmallSharpRuntime.WidgetProp(_r3, "text", SmallSharpRuntime.Concat("Elapsed Seconds: ", SmallSharpRuntime.AsString(SmallSharpRuntime.At(model, new SmallSharpSymbol("seconds"))))); return SmallSharpRuntime.WidgetProp(_r3, "fontSize", 18); }))()); _ = SmallSharpRuntime.WidgetAdd(_r1, ((Func<object?>)(() => { object? _r4 = new SmallSharpWidget("Label"); _ = SmallSharpRuntime.WidgetProp(_r4, "text", SmallSharpRuntime.Concat("Banner: ", SmallSharpRuntime.AsString(SmallSharpRuntime.At(model, new SmallSharpSymbol("banner"))))); return SmallSharpRuntime.WidgetProp(_r4, "fontSize", 15); }))()); _ = SmallSharpRuntime.WidgetAdd(_r1, ((Func<object?>)(() => { object? _r5 = new SmallSharpWidget("Label"); _ = SmallSharpRuntime.WidgetProp(_r5, "text", SmallSharpRuntime.Concat("Last Job Result: ", SmallSharpRuntime.AsString(SmallSharpRuntime.At(model, new SmallSharpSymbol("result"))))); return SmallSharpRuntime.WidgetProp(_r5, "fontSize", 15); }))()); _ = SmallSharpRuntime.WidgetAdd(_r1, ((Func<object?>)(() => { object? _r6 = new SmallSharpWidget("HorizontalStack"); _ = SmallSharpRuntime.WidgetProp(_r6, "spacing", 10); _ = SmallSharpRuntime.WidgetAdd(_r6, ((Func<object?>)(() => { object? _r7 = new SmallSharpWidget("Button"); _ = SmallSharpRuntime.WidgetProp(_r7, "text", "Start / Pause Timer"); return SmallSharpRuntime.WidgetProp(_r7, "onTap", (Func<object?>)(() => { return SmallSharpRuntime.CallBlock(dispatch, new SmallSharpSymbol("toggle")); })); }))()); _ = SmallSharpRuntime.WidgetAdd(_r6, ((Func<object?>)(() => { object? _r8 = new SmallSharpWidget("Button"); _ = SmallSharpRuntime.WidgetProp(_r8, "text", "Run Background Job"); return SmallSharpRuntime.WidgetProp(_r8, "onTap", (Func<object?>)(() => { return SmallSharpRuntime.CallBlock(dispatch, new SmallSharpSymbol("runJob")); })); }))()); _ = SmallSharpRuntime.WidgetAdd(_r6, ((Func<object?>)(() => { object? _r9 = new SmallSharpWidget("Button"); _ = SmallSharpRuntime.WidgetProp(_r9, "text", "Cancel Job"); return SmallSharpRuntime.WidgetProp(_r9, "onTap", (Func<object?>)(() => { return SmallSharpRuntime.CallBlock(dispatch, new SmallSharpSymbol("cancelJob")); })); }))()); return _r6; }))()); return _r1; }))();
    }
}

public partial class FlyoutMenuApp : SmalltalkMVUAppBase
{

    public override object? Init()
    {
        return SmallSharpRuntime.Dict((new SmallSharpSymbol("menuOpen"), false), (new SmallSharpSymbol("page"), "Home"));
    }

    public override object? UpdateModel(object? msg, object? model)
    {
        return SmallSharpRuntime.Match(msg, (new SmallSharpSymbol("toggleMenu"), (Func<object?>)(() => { return SmallSharpRuntime.AtPutImmutable(model, new SmallSharpSymbol("menuOpen"), (SmallSharpRuntime.Bool(SmallSharpRuntime.At(model, new SmallSharpSymbol("menuOpen"))) ? SmallSharpRuntime.CallBlock((Func<object?>)(() => { return false; })) : SmallSharpRuntime.CallBlock((Func<object?>)(() => { return true; })))); })), (new SmallSharpSymbol("closeMenu"), (Func<object?>)(() => { return SmallSharpRuntime.AtPutImmutable(model, new SmallSharpSymbol("menuOpen"), false); })), (new SmallSharpSymbol("showHome"), (Func<object?>)(() => { return SmallSharpRuntime.AtPutImmutable(SmallSharpRuntime.AtPutImmutable(model, new SmallSharpSymbol("page"), "Home"), new SmallSharpSymbol("menuOpen"), false); })), (new SmallSharpSymbol("showSettings"), (Func<object?>)(() => { return SmallSharpRuntime.AtPutImmutable(SmallSharpRuntime.AtPutImmutable(model, new SmallSharpSymbol("page"), "Settings"), new SmallSharpSymbol("menuOpen"), false); })), (new SmallSharpSymbol("_"), (Func<object?>)(() => { return model; })));
    }

    public override object? ViewDispatch(object? model, object? dispatch)
    {
        return ((Func<object?>)(() => { object? _r1 = new SmallSharpWidget("Flyout"); _ = SmallSharpRuntime.WidgetProp(_r1, "isOpen", SmallSharpRuntime.At(model, new SmallSharpSymbol("menuOpen"))); _ = SmallSharpRuntime.WidgetProp(_r1, "paneWidth", 250); _ = SmallSharpRuntime.WidgetProp(_r1, "onDismiss", (Func<object?>)(() => { return SmallSharpRuntime.CallBlock(dispatch, new SmallSharpSymbol("closeMenu")); })); _ = SmallSharpRuntime.WidgetSetChild(_r1, 0, ((Func<object?>)(() => { object? _r2 = new SmallSharpWidget("VerticalStack"); _ = SmallSharpRuntime.WidgetProp(_r2, "spacing", 12); _ = SmallSharpRuntime.WidgetProp(_r2, "padding", 16); _ = SmallSharpRuntime.WidgetProp(_r2, "backgroundColor", "#1E1E2E"); _ = SmallSharpRuntime.WidgetAdd(_r2, ((Func<object?>)(() => { object? _r3 = new SmallSharpWidget("Label"); _ = SmallSharpRuntime.WidgetProp(_r3, "text", "Menu"); _ = SmallSharpRuntime.WidgetProp(_r3, "fontSize", 20); _ = SmallSharpRuntime.WidgetFlag(_r3, "bold"); return _r3; }))()); _ = SmallSharpRuntime.WidgetAdd(_r2, ((Func<object?>)(() => { object? _r4 = new SmallSharpWidget("Button"); _ = SmallSharpRuntime.WidgetProp(_r4, "text", "Home"); _ = SmallSharpRuntime.WidgetProp(_r4, "onTap", (Func<object?>)(() => { return SmallSharpRuntime.CallBlock(dispatch, new SmallSharpSymbol("showHome")); })); return _r4; }))()); _ = SmallSharpRuntime.WidgetAdd(_r2, ((Func<object?>)(() => { object? _r5 = new SmallSharpWidget("Button"); _ = SmallSharpRuntime.WidgetProp(_r5, "text", "Settings"); _ = SmallSharpRuntime.WidgetProp(_r5, "onTap", (Func<object?>)(() => { return SmallSharpRuntime.CallBlock(dispatch, new SmallSharpSymbol("showSettings")); })); return _r5; }))()); return _r2; }))()); _ = SmallSharpRuntime.WidgetSetChild(_r1, 1, ((Func<object?>)(() => { object? _r6 = new SmallSharpWidget("VerticalStack"); _ = SmallSharpRuntime.WidgetProp(_r6, "spacing", 14); _ = SmallSharpRuntime.WidgetProp(_r6, "padding", 20); _ = SmallSharpRuntime.WidgetAdd(_r6, ((Func<object?>)(() => { object? _r7 = new SmallSharpWidget("Button"); _ = SmallSharpRuntime.WidgetProp(_r7, "text", "Open menu"); _ = SmallSharpRuntime.WidgetProp(_r7, "onTap", (Func<object?>)(() => { return SmallSharpRuntime.CallBlock(dispatch, new SmallSharpSymbol("toggleMenu")); })); return _r7; }))()); _ = SmallSharpRuntime.WidgetAdd(_r6, ((Func<object?>)(() => { object? _r8 = new SmallSharpWidget("Label"); _ = SmallSharpRuntime.WidgetProp(_r8, "text", SmallSharpRuntime.Concat("Page: ", SmallSharpRuntime.AsString(SmallSharpRuntime.At(model, new SmallSharpSymbol("page"))))); _ = SmallSharpRuntime.WidgetProp(_r8, "fontSize", 22); _ = SmallSharpRuntime.WidgetFlag(_r8, "bold"); return _r8; }))()); return _r6; }))()); return _r1; }))();
    }
}

