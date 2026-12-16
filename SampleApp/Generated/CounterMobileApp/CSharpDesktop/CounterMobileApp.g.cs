#nullable enable
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace TalkDSL.Desktop;

public partial class CounterApp : SmalltalkMVUAppBase
{

    public override object? Init()
    {
        return TalkDSLRuntime.Dict((new TalkDSLSymbol("count"), 0), (new TalkDSLSymbol("step"), 1));
    }

    public override object? UpdateModel(object? msg, object? model)
    {
        object? count = null;
        object? step = null;
        count = TalkDSLRuntime.At(model, new TalkDSLSymbol("count"));
        step = TalkDSLRuntime.At(model, new TalkDSLSymbol("step"));
        if (TalkDSLRuntime.Bool(TalkDSLRuntime.Eq(msg, Msg.Increment)))
        {
            return TalkDSLRuntime.AtPutImmutable(model, new TalkDSLSymbol("count"), TalkDSLRuntime.Add(count, step));
        }
        if (TalkDSLRuntime.Bool(TalkDSLRuntime.Eq(msg, Msg.Decrement)))
        {
            return TalkDSLRuntime.AtPutImmutable(model, new TalkDSLSymbol("count"), TalkDSLRuntime.Sub(count, step));
        }
        return model;
    }

    public override object? ViewDispatch(object? model, object? dispatch)
    {
        return ((Func<object?>)(() => { object? _r1 = new TalkDSLWidget("VerticalStack"); _ = TalkDSLRuntime.WidgetProp(_r1, "text", TalkDSLRuntime.AsString(TalkDSLRuntime.At(model, new TalkDSLSymbol("count")))); _ = TalkDSLRuntime.WidgetProp(_r1, "spacing", 16); _ = TalkDSLRuntime.WidgetProp(_r1, "padding", 24); _ = TalkDSLRuntime.WidgetProp(_r1, "onTap", (Func<object?>)(() => { return TalkDSLRuntime.CallBlock(dispatch, Msg.Decrement); })); _ = TalkDSLRuntime.WidgetAdd(_r1, ((Func<object?>)(() => { object? _r2 = new TalkDSLWidget("Label"); _ = TalkDSLRuntime.WidgetProp(_r2, "text", TalkDSLRuntime.Concat("Count: ", TalkDSLRuntime.AsString(TalkDSLRuntime.At(model, new TalkDSLSymbol("count"))))); _ = TalkDSLRuntime.WidgetProp(_r2, "fontSize", 28); _ = TalkDSLRuntime.WidgetFlag(_r2, "bold"); return _r2; }))()); _ = TalkDSLRuntime.WidgetAdd(_r1, ((Func<object?>)(() => { object? _r3 = new TalkDSLWidget("HorizontalStack"); _ = TalkDSLRuntime.WidgetProp(_r3, "spacing", 20); _ = TalkDSLRuntime.WidgetAdd(_r3, ((Func<object?>)(() => { object? _r4 = new TalkDSLWidget("Button"); _ = TalkDSLRuntime.WidgetProp(_r4, "text", "-"); _ = TalkDSLRuntime.WidgetProp(_r4, "onTap", (Func<object?>)(() => { return TalkDSLRuntime.CallBlock(dispatch, Msg.Decrement); })); return _r4; }))()); _ = TalkDSLRuntime.WidgetAdd(_r3, ((Func<object?>)(() => { object? _r5 = new TalkDSLWidget("Button"); _ = TalkDSLRuntime.WidgetProp(_r5, "text", "+"); _ = TalkDSLRuntime.WidgetProp(_r5, "onTap", (Func<object?>)(() => { return TalkDSLRuntime.CallBlock(dispatch, Msg.Increment); })); return _r5; }))()); return _r3; }))()); return _r1; }))();
    }
}

public partial class TodoApp : SmalltalkMVUAppBase
{

    public override object? Init()
    {
        return TalkDSLRuntime.Dict((new TalkDSLSymbol("items"), new List<object?> { "Design TalkDSL AST", "Extract Native Project", "Ship Zero-Bridge App" }));
    }

    public override object? UpdateModel(object? msg, object? model)
    {
        object? items = null;
        items = TalkDSLRuntime.At(model, new TalkDSLSymbol("items"));
        return TalkDSLRuntime.Match(msg, (Msg.AddSample, (Func<object?>)(() => { return TalkDSLRuntime.AtPutImmutable(model, new TalkDSLSymbol("items"), TalkDSLRuntime.AddImmutable(items, "New Task Item")); })), (Msg.RemoveLast, (Func<object?>)(() => { return TalkDSLRuntime.AtPutImmutable(model, new TalkDSLSymbol("items"), TalkDSLRuntime.RemoveAtImmutable(items, TalkDSLRuntime.Size(items))); })), (new TalkDSLSymbol("_"), (Func<object?>)(() => { return model; })));
    }

    public override object? ViewDispatch(object? model, object? dispatch)
    {
        return ((Func<object?>)(() => { object? _r1 = new TalkDSLWidget("VerticalStack"); _ = TalkDSLRuntime.WidgetProp(_r1, "spacing", 14); _ = TalkDSLRuntime.WidgetProp(_r1, "padding", 20); _ = TalkDSLRuntime.WidgetAdd(_r1, ((Func<object?>)(() => { object? _r2 = new TalkDSLWidget("Label"); _ = TalkDSLRuntime.WidgetProp(_r2, "text", "TalkDSL Todo List"); _ = TalkDSLRuntime.WidgetProp(_r2, "fontSize", 24); return TalkDSLRuntime.WidgetFlag(_r2, "bold"); }))()); _ = TalkDSLRuntime.WidgetAdd(_r1, ((Func<object?>)(() => { object? _r3 = new TalkDSLWidget("HorizontalStack"); _ = TalkDSLRuntime.WidgetProp(_r3, "spacing", 10); _ = TalkDSLRuntime.WidgetAdd(_r3, ((Func<object?>)(() => { object? _r4 = new TalkDSLWidget("Button"); _ = TalkDSLRuntime.WidgetProp(_r4, "text", "+ Add Task"); return TalkDSLRuntime.WidgetProp(_r4, "onTap", (Func<object?>)(() => { return TalkDSLRuntime.CallBlock(dispatch, Msg.AddSample); })); }))()); _ = TalkDSLRuntime.WidgetAdd(_r3, ((Func<object?>)(() => { object? _r5 = new TalkDSLWidget("Button"); _ = TalkDSLRuntime.WidgetProp(_r5, "text", "Remove Last"); return TalkDSLRuntime.WidgetProp(_r5, "onTap", (Func<object?>)(() => { return TalkDSLRuntime.CallBlock(dispatch, Msg.RemoveLast); })); }))()); return _r3; }))()); _ = TalkDSLRuntime.WidgetAdd(_r1, ((Func<object?>)(() => { object? _r6 = new TalkDSLWidget("ListView"); _ = TalkDSLRuntime.WidgetProp(_r6, "items", TalkDSLRuntime.At(model, new TalkDSLSymbol("items"))); return TalkDSLRuntime.WidgetProp(_r6, "spacing", 8); }))()); return _r1; }))();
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
        total = Math.Round((double)TalkDSLRuntime.Double(amount) * (1.0 + (double)TalkDSLRuntime.Double(rate)), 2);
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
        return ((Func<object?>)(() => { object? _r1 = base.ViewDispatch(model, dispatch); _ = TalkDSLRuntime.WidgetProp(_r1, "backgroundColor", new TalkDSLSymbol("blue")); return _r1; }))();
    }
}

public partial class AsyncDemoApp : SmalltalkMVUAppBase
{

    public override object? Init()
    {
        return TalkDSLRuntime.Dict((new TalkDSLSymbol("status"), "Idle"), (new TalkDSLSymbol("ticks"), 0), (new TalkDSLSymbol("response"), "Click Start Timer or Fetch HTTP"));
    }

    public override object? UpdateModel(object? msg, object? model)
    {
        object? rawType = null;
        object? msgType = null;
        rawType = TalkDSLRuntime.At(msg, Msg.Type);
        msgType = (TalkDSLRuntime.Bool(TalkDSLRuntime.Eq(rawType, null)) ? TalkDSLRuntime.CallBlock((Func<object?>)(() => { return msg; })) : TalkDSLRuntime.CallBlock((Func<object?>)(() => { return rawType; })));
        return TalkDSLRuntime.Match(msgType, (Msg.StartTimer, (Func<object?>)(() => { return TalkDSLRuntime.WithCmd(TalkDSLRuntime.AtPutImmutable(model, new TalkDSLSymbol("status"), "Timer running (800ms)..."), TalkDSLCmd.Delay(800, Msg.TimerDone, new TalkDSLSymbol("timer"))); })), (Msg.TimerDone, (Func<object?>)(() => { return TalkDSLRuntime.AtPutImmutable(TalkDSLRuntime.AtPutImmutable(model, new TalkDSLSymbol("status"), "Timer completed"), new TalkDSLSymbol("ticks"), TalkDSLRuntime.Add(TalkDSLRuntime.At(model, new TalkDSLSymbol("ticks")), 1)); })), (Msg.FetchHttp, (Func<object?>)(() => { return TalkDSLRuntime.WithCmd(TalkDSLRuntime.AtPutImmutable(model, new TalkDSLSymbol("status"), "Fetching https://httpbin.org/uuid ..."), TalkDSLRuntime.TaskToCmd(TalkDSLHttp.Get("https://httpbin.org/uuid"), Msg.FetchHttp, (Func<object?, object?>)((object? body) => { return TalkDSLRuntime.Dict((Msg.Type, Msg.HttpLoaded), (Msg.Payload, body)); }), (Func<object?, object?>)((object? err) => { return TalkDSLRuntime.Dict((Msg.Type, Msg.HttpFailed), (Msg.Error, err)); }))); })), (Msg.HttpLoaded, (Func<object?>)(() => { return TalkDSLRuntime.AtPutImmutable(TalkDSLRuntime.AtPutImmutable(model, new TalkDSLSymbol("status"), "HTTP Loaded"), new TalkDSLSymbol("response"), TalkDSLRuntime.At(msg, Msg.Payload)); })), (Msg.HttpFailed, (Func<object?>)(() => { return TalkDSLRuntime.AtPutImmutable(TalkDSLRuntime.AtPutImmutable(model, new TalkDSLSymbol("status"), "HTTP Error"), new TalkDSLSymbol("response"), TalkDSLRuntime.At(msg, Msg.Error)); })), (Msg.CancelAll, (Func<object?>)(() => { return TalkDSLRuntime.WithCmd(TalkDSLRuntime.AtPutImmutable(model, new TalkDSLSymbol("status"), "Cancelled in-flight commands"), TalkDSLCmd.Batch(new List<object?> { TalkDSLCmd.Cancel(new TalkDSLSymbol("timer")), TalkDSLCmd.Cancel(Msg.FetchHttp) })); })), (new TalkDSLSymbol("_"), (Func<object?>)(() => { return model; })));
    }

    public override object? ViewDispatch(object? model, object? dispatch)
    {
        return ((Func<object?>)(() => { object? _r1 = new TalkDSLWidget("VerticalStack"); _ = TalkDSLRuntime.WidgetProp(_r1, "spacing", 14); _ = TalkDSLRuntime.WidgetProp(_r1, "padding", 20); _ = TalkDSLRuntime.WidgetAdd(_r1, ((Func<object?>)(() => { object? _r2 = new TalkDSLWidget("Label"); _ = TalkDSLRuntime.WidgetProp(_r2, "text", "TalkDSL Async MVU Demo"); _ = TalkDSLRuntime.WidgetProp(_r2, "fontSize", 24); return TalkDSLRuntime.WidgetFlag(_r2, "bold"); }))()); _ = TalkDSLRuntime.WidgetAdd(_r1, ((Func<object?>)(() => { object? _r3 = new TalkDSLWidget("Label"); _ = TalkDSLRuntime.WidgetProp(_r3, "text", TalkDSLRuntime.Concat("Status: ", TalkDSLRuntime.AsString(TalkDSLRuntime.At(model, new TalkDSLSymbol("status"))))); return TalkDSLRuntime.WidgetProp(_r3, "fontSize", 16); }))()); _ = TalkDSLRuntime.WidgetAdd(_r1, ((Func<object?>)(() => { object? _r4 = new TalkDSLWidget("Label"); _ = TalkDSLRuntime.WidgetProp(_r4, "text", TalkDSLRuntime.Concat("Completed Timers: ", TalkDSLRuntime.AsString(TalkDSLRuntime.At(model, new TalkDSLSymbol("ticks"))))); return TalkDSLRuntime.WidgetProp(_r4, "fontSize", 16); }))()); _ = TalkDSLRuntime.WidgetAdd(_r1, ((Func<object?>)(() => { object? _r5 = new TalkDSLWidget("Label"); _ = TalkDSLRuntime.WidgetProp(_r5, "text", TalkDSLRuntime.Concat("Response: ", TalkDSLRuntime.AsString(TalkDSLRuntime.At(model, new TalkDSLSymbol("response"))))); return TalkDSLRuntime.WidgetProp(_r5, "fontSize", 14); }))()); _ = TalkDSLRuntime.WidgetAdd(_r1, ((Func<object?>)(() => { object? _r6 = new TalkDSLWidget("HorizontalStack"); _ = TalkDSLRuntime.WidgetProp(_r6, "spacing", 10); _ = TalkDSLRuntime.WidgetAdd(_r6, ((Func<object?>)(() => { object? _r7 = new TalkDSLWidget("Button"); _ = TalkDSLRuntime.WidgetProp(_r7, "text", "Start Timer (800ms)"); return TalkDSLRuntime.WidgetProp(_r7, "onTap", (Func<object?>)(() => { return TalkDSLRuntime.CallBlock(dispatch, Msg.StartTimer); })); }))()); _ = TalkDSLRuntime.WidgetAdd(_r6, ((Func<object?>)(() => { object? _r8 = new TalkDSLWidget("Button"); _ = TalkDSLRuntime.WidgetProp(_r8, "text", "Fetch HTTP"); return TalkDSLRuntime.WidgetProp(_r8, "onTap", (Func<object?>)(() => { return TalkDSLRuntime.CallBlock(dispatch, Msg.FetchHttp); })); }))()); _ = TalkDSLRuntime.WidgetAdd(_r6, ((Func<object?>)(() => { object? _r9 = new TalkDSLWidget("Button"); _ = TalkDSLRuntime.WidgetProp(_r9, "text", "Cancel Active"); return TalkDSLRuntime.WidgetProp(_r9, "onTap", (Func<object?>)(() => { return TalkDSLRuntime.CallBlock(dispatch, Msg.CancelAll); })); }))()); return _r6; }))()); return _r1; }))();
    }
}

public partial class AsyncTimerApp : SmalltalkMVUAppBase
{

    public override object? Init()
    {
        return TalkDSLRuntime.Dict((new TalkDSLSymbol("running"), false), (new TalkDSLSymbol("seconds"), 0), (new TalkDSLSymbol("banner"), "Ready"), (new TalkDSLSymbol("result"), "None"));
    }

    public override object? Subscriptions(object? model)
    {
        if (TalkDSLRuntime.Bool(TalkDSLRuntime.At(model, new TalkDSLSymbol("running"))))
        {
            return TalkDSLSub.Every(new TalkDSLSymbol("clock"), 1000, Msg.Tick);
        }
        return TalkDSLSub.None;
    }

    public override object? UpdateModel(object? msg, object? model)
    {
        object? rawType = null;
        object? msgType = null;
        rawType = TalkDSLRuntime.At(msg, Msg.Type);
        msgType = (TalkDSLRuntime.Bool(TalkDSLRuntime.Eq(rawType, null)) ? TalkDSLRuntime.CallBlock((Func<object?>)(() => { return msg; })) : TalkDSLRuntime.CallBlock((Func<object?>)(() => { return rawType; })));
        return TalkDSLRuntime.Match(msgType, (Msg.Toggle, (Func<object?>)(() => { object? nextRunning = null; nextRunning = (TalkDSLRuntime.Bool(TalkDSLRuntime.At(model, new TalkDSLSymbol("running"))) ? TalkDSLRuntime.CallBlock((Func<object?>)(() => { return false; })) : TalkDSLRuntime.CallBlock((Func<object?>)(() => { return true; }))); return TalkDSLRuntime.AtPutImmutable(TalkDSLRuntime.AtPutImmutable(model, new TalkDSLSymbol("running"), nextRunning), new TalkDSLSymbol("banner"), (TalkDSLRuntime.Bool(nextRunning) ? TalkDSLRuntime.CallBlock((Func<object?>)(() => { return "Timer running"; })) : TalkDSLRuntime.CallBlock((Func<object?>)(() => { return "Timer paused"; })))); })), (Msg.Tick, (Func<object?>)(() => { return TalkDSLRuntime.AtPutImmutable(model, new TalkDSLSymbol("seconds"), TalkDSLRuntime.Add(TalkDSLRuntime.At(model, new TalkDSLSymbol("seconds")), 1)); })), (Msg.RunJob, (Func<object?>)(() => { return TalkDSLRuntime.WithCmd(TalkDSLRuntime.AtPutImmutable(model, new TalkDSLSymbol("banner"), "Computing in background..."), TalkDSLCmd.Run((Func<object?>)(() => { return TalkDSLRuntime.Mul(TalkDSLRuntime.Add(100, 25), 4); }), (Func<object?, object?>)((object? val) => { return TalkDSLRuntime.Dict((Msg.Type, Msg.JobDone), (Msg.Value, val)); }), (Func<object?, object?>)((object? err) => { return TalkDSLRuntime.Dict((Msg.Type, Msg.JobFailed), (Msg.Error, err)); }), new TalkDSLSymbol("compute"))); })), (Msg.JobDone, (Func<object?>)(() => { return TalkDSLRuntime.WithCmd(TalkDSLRuntime.AtPutImmutable(TalkDSLRuntime.AtPutImmutable(model, new TalkDSLSymbol("result"), TalkDSLRuntime.AsString(TalkDSLRuntime.At(msg, Msg.Value))), new TalkDSLSymbol("banner"), "Background job finished"), TalkDSLCmd.Delay(1200, Msg.ClearBanner)); })), (Msg.JobFailed, (Func<object?>)(() => { return TalkDSLRuntime.AtPutImmutable(TalkDSLRuntime.AtPutImmutable(model, new TalkDSLSymbol("result"), TalkDSLRuntime.AsString(TalkDSLRuntime.At(msg, Msg.Error))), new TalkDSLSymbol("banner"), "Background job failed"); })), (Msg.CancelJob, (Func<object?>)(() => { return TalkDSLRuntime.WithCmd(TalkDSLRuntime.AtPutImmutable(model, new TalkDSLSymbol("banner"), "Cancelled background job"), TalkDSLCmd.Batch(new List<object?> { TalkDSLCmd.Cancel(new TalkDSLSymbol("compute")), TalkDSLCmd.Delay(600, Msg.ClearBanner) })); })), (Msg.ClearBanner, (Func<object?>)(() => { return TalkDSLRuntime.AtPutImmutable(model, new TalkDSLSymbol("banner"), "Ready"); })), (new TalkDSLSymbol("_"), (Func<object?>)(() => { return model; })));
    }

    public override object? ViewDispatch(object? model, object? dispatch)
    {
        return ((Func<object?>)(() => { object? _r1 = new TalkDSLWidget("VerticalStack"); _ = TalkDSLRuntime.WidgetProp(_r1, "spacing", 14); _ = TalkDSLRuntime.WidgetProp(_r1, "padding", 20); _ = TalkDSLRuntime.WidgetAdd(_r1, ((Func<object?>)(() => { object? _r2 = new TalkDSLWidget("Label"); _ = TalkDSLRuntime.WidgetProp(_r2, "text", "TalkDSL Multitasking (Cmd + Sub)"); _ = TalkDSLRuntime.WidgetProp(_r2, "fontSize", 22); return TalkDSLRuntime.WidgetFlag(_r2, "bold"); }))()); _ = TalkDSLRuntime.WidgetAdd(_r1, ((Func<object?>)(() => { object? _r3 = new TalkDSLWidget("Label"); _ = TalkDSLRuntime.WidgetProp(_r3, "text", TalkDSLRuntime.Concat("Elapsed Seconds: ", TalkDSLRuntime.AsString(TalkDSLRuntime.At(model, new TalkDSLSymbol("seconds"))))); return TalkDSLRuntime.WidgetProp(_r3, "fontSize", 18); }))()); _ = TalkDSLRuntime.WidgetAdd(_r1, ((Func<object?>)(() => { object? _r4 = new TalkDSLWidget("Label"); _ = TalkDSLRuntime.WidgetProp(_r4, "text", TalkDSLRuntime.Concat("Banner: ", TalkDSLRuntime.AsString(TalkDSLRuntime.At(model, new TalkDSLSymbol("banner"))))); return TalkDSLRuntime.WidgetProp(_r4, "fontSize", 15); }))()); _ = TalkDSLRuntime.WidgetAdd(_r1, ((Func<object?>)(() => { object? _r5 = new TalkDSLWidget("Label"); _ = TalkDSLRuntime.WidgetProp(_r5, "text", TalkDSLRuntime.Concat("Last Job Result: ", TalkDSLRuntime.AsString(TalkDSLRuntime.At(model, new TalkDSLSymbol("result"))))); return TalkDSLRuntime.WidgetProp(_r5, "fontSize", 15); }))()); _ = TalkDSLRuntime.WidgetAdd(_r1, ((Func<object?>)(() => { object? _r6 = new TalkDSLWidget("HorizontalStack"); _ = TalkDSLRuntime.WidgetProp(_r6, "spacing", 10); _ = TalkDSLRuntime.WidgetAdd(_r6, ((Func<object?>)(() => { object? _r7 = new TalkDSLWidget("Button"); _ = TalkDSLRuntime.WidgetProp(_r7, "text", "Start / Pause Timer"); return TalkDSLRuntime.WidgetProp(_r7, "onTap", (Func<object?>)(() => { return TalkDSLRuntime.CallBlock(dispatch, Msg.Toggle); })); }))()); _ = TalkDSLRuntime.WidgetAdd(_r6, ((Func<object?>)(() => { object? _r8 = new TalkDSLWidget("Button"); _ = TalkDSLRuntime.WidgetProp(_r8, "text", "Run Background Job"); return TalkDSLRuntime.WidgetProp(_r8, "onTap", (Func<object?>)(() => { return TalkDSLRuntime.CallBlock(dispatch, Msg.RunJob); })); }))()); _ = TalkDSLRuntime.WidgetAdd(_r6, ((Func<object?>)(() => { object? _r9 = new TalkDSLWidget("Button"); _ = TalkDSLRuntime.WidgetProp(_r9, "text", "Cancel Job"); return TalkDSLRuntime.WidgetProp(_r9, "onTap", (Func<object?>)(() => { return TalkDSLRuntime.CallBlock(dispatch, Msg.CancelJob); })); }))()); return _r6; }))()); return _r1; }))();
    }
}

public partial class FlyoutMenuApp : SmalltalkMVUAppBase
{

    public override object? Init()
    {
        return TalkDSLRuntime.Dict((new TalkDSLSymbol("menuOpen"), false), (new TalkDSLSymbol("page"), "Home"));
    }

    public override object? UpdateModel(object? msg, object? model)
    {
        return TalkDSLRuntime.Match(msg, (Msg.ToggleMenu, (Func<object?>)(() => { return TalkDSLRuntime.AtPutImmutable(model, new TalkDSLSymbol("menuOpen"), (TalkDSLRuntime.Bool(TalkDSLRuntime.At(model, new TalkDSLSymbol("menuOpen"))) ? TalkDSLRuntime.CallBlock((Func<object?>)(() => { return false; })) : TalkDSLRuntime.CallBlock((Func<object?>)(() => { return true; })))); })), (Msg.CloseMenu, (Func<object?>)(() => { return TalkDSLRuntime.AtPutImmutable(model, new TalkDSLSymbol("menuOpen"), false); })), (Msg.ShowHome, (Func<object?>)(() => { return TalkDSLRuntime.AtPutImmutable(TalkDSLRuntime.AtPutImmutable(model, new TalkDSLSymbol("page"), "Home"), new TalkDSLSymbol("menuOpen"), false); })), (Msg.ShowSettings, (Func<object?>)(() => { return TalkDSLRuntime.AtPutImmutable(TalkDSLRuntime.AtPutImmutable(model, new TalkDSLSymbol("page"), "Settings"), new TalkDSLSymbol("menuOpen"), false); })), (new TalkDSLSymbol("_"), (Func<object?>)(() => { return model; })));
    }

    public override object? ViewDispatch(object? model, object? dispatch)
    {
        return ((Func<object?>)(() => { object? _r1 = new TalkDSLWidget("Flyout"); _ = TalkDSLRuntime.WidgetProp(_r1, "isOpen", TalkDSLRuntime.At(model, new TalkDSLSymbol("menuOpen"))); _ = TalkDSLRuntime.WidgetProp(_r1, "paneWidth", 250); _ = TalkDSLRuntime.WidgetProp(_r1, "onDismiss", (Func<object?>)(() => { return TalkDSLRuntime.CallBlock(dispatch, Msg.CloseMenu); })); _ = TalkDSLRuntime.WidgetSetChild(_r1, 0, ((Func<object?>)(() => { object? _r2 = new TalkDSLWidget("VerticalStack"); _ = TalkDSLRuntime.WidgetProp(_r2, "spacing", 12); _ = TalkDSLRuntime.WidgetProp(_r2, "padding", 16); _ = TalkDSLRuntime.WidgetProp(_r2, "backgroundColor", "#1E1E2E"); _ = TalkDSLRuntime.WidgetAdd(_r2, ((Func<object?>)(() => { object? _r3 = new TalkDSLWidget("Label"); _ = TalkDSLRuntime.WidgetProp(_r3, "text", "Menu"); _ = TalkDSLRuntime.WidgetProp(_r3, "fontSize", 20); _ = TalkDSLRuntime.WidgetFlag(_r3, "bold"); return _r3; }))()); _ = TalkDSLRuntime.WidgetAdd(_r2, ((Func<object?>)(() => { object? _r4 = new TalkDSLWidget("Button"); _ = TalkDSLRuntime.WidgetProp(_r4, "text", "Home"); _ = TalkDSLRuntime.WidgetProp(_r4, "onTap", (Func<object?>)(() => { return TalkDSLRuntime.CallBlock(dispatch, Msg.ShowHome); })); return _r4; }))()); _ = TalkDSLRuntime.WidgetAdd(_r2, ((Func<object?>)(() => { object? _r5 = new TalkDSLWidget("Button"); _ = TalkDSLRuntime.WidgetProp(_r5, "text", "Settings"); _ = TalkDSLRuntime.WidgetProp(_r5, "onTap", (Func<object?>)(() => { return TalkDSLRuntime.CallBlock(dispatch, Msg.ShowSettings); })); return _r5; }))()); return _r2; }))()); _ = TalkDSLRuntime.WidgetSetChild(_r1, 1, ((Func<object?>)(() => { object? _r6 = new TalkDSLWidget("VerticalStack"); _ = TalkDSLRuntime.WidgetProp(_r6, "spacing", 14); _ = TalkDSLRuntime.WidgetProp(_r6, "padding", 20); _ = TalkDSLRuntime.WidgetAdd(_r6, ((Func<object?>)(() => { object? _r7 = new TalkDSLWidget("Button"); _ = TalkDSLRuntime.WidgetProp(_r7, "text", "Open menu"); _ = TalkDSLRuntime.WidgetProp(_r7, "onTap", (Func<object?>)(() => { return TalkDSLRuntime.CallBlock(dispatch, Msg.ToggleMenu); })); return _r7; }))()); _ = TalkDSLRuntime.WidgetAdd(_r6, ((Func<object?>)(() => { object? _r8 = new TalkDSLWidget("Label"); _ = TalkDSLRuntime.WidgetProp(_r8, "text", TalkDSLRuntime.Concat("Page: ", TalkDSLRuntime.AsString(TalkDSLRuntime.At(model, new TalkDSLSymbol("page"))))); _ = TalkDSLRuntime.WidgetProp(_r8, "fontSize", 22); _ = TalkDSLRuntime.WidgetFlag(_r8, "bold"); return _r8; }))()); return _r6; }))()); return _r1; }))();
    }
}

