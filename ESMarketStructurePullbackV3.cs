using System;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Media;
using NinjaTrader.Cbi;
using NinjaTrader.Data;
using NinjaTrader.Gui;
using NinjaTrader.Gui.Chart;
using NinjaTrader.Gui.Tools;
using NinjaTrader.NinjaScript;
using NinjaTrader.NinjaScript.Indicators;
using NinjaTrader.NinjaScript.DrawingTools;

namespace NinjaTrader.NinjaScript.Strategies {
public class ESMarketStructurePullbackV3 : Strategy {

    // ── Setup toggles (trading) ──────────────────────────────
    [NinjaScriptProperty] public bool S1First21      { get; set; }
    [NinjaScriptProperty] public bool S2Momentum10   { get; set; }
    [NinjaScriptProperty] public bool S3Reclaim21    { get; set; }
    [NinjaScriptProperty] public bool S4VWAP50       { get; set; }
    [NinjaScriptProperty] public bool S5Recovery     { get; set; }
    [NinjaScriptProperty] public bool S6Compression  { get; set; }
    [NinjaScriptProperty] public bool S7Exhaustion   { get; set; }
    [NinjaScriptProperty] public bool S8MeanReversion{ get; set; }

    // ── Directional / session ────────────────────────────────
    [NinjaScriptProperty] public bool Longs      { get; set; }
    [NinjaScriptProperty] public bool Shorts     { get; set; }
    [NinjaScriptProperty] public bool ForwardOnly{ get; set; }
    [NinjaScriptProperty] public bool Annotate   { get; set; }
    [NinjaScriptProperty, Range(0,235959)] public int StartHHmmss{ get; set; }
    [NinjaScriptProperty, Range(0,235959)] public int EndHHmmss  { get; set; }
    [NinjaScriptProperty, Range(1,20)]     public int ExpiryBars { get; set; }

    // ── Risk management ──────────────────────────────────────
    [NinjaScriptProperty, Range(1,100)]       public int    MaxLosses{ get; set; }
    [NinjaScriptProperty, Range(1,100)]       public int    TradeSize{ get; set; }
    [NinjaScriptProperty, Range(1,100)]       public int    TargetQty{ get; set; }
    [NinjaScriptProperty, Range(0.1,20.0)]    public double TargetR  { get; set; }
    [NinjaScriptProperty]                     public bool   Runner   { get; set; }
    [NinjaScriptProperty]                     public bool   BreakEven{ get; set; }
    [NinjaScriptProperty]                     public bool   Use200   { get; set; }
    [NinjaScriptProperty]                     public bool   UseVWAP  { get; set; }
    [NinjaScriptProperty]                     public bool   Csv      { get; set; }
    [NinjaScriptProperty, Range(0.0,1000000.0)] public double RiskCap  { get; set; }
    [NinjaScriptProperty, Range(1,100)]         public int    MaxTrades{ get; set; }
    [NinjaScriptProperty, Range(1.0,1000000.0)] public double DailyLoss{ get; set; }

    // ── Research / diagnostics (NEW) ─────────────────────────
    [NinjaScriptProperty] public bool ScanAll      { get; set; }
    [NinjaScriptProperty] public bool ShowDashboard{ get; set; }
    [NinjaScriptProperty] public bool ShowNearMiss { get; set; }

    // ── Configurable S1 filters (NEW — defaults match original hardcoded values) ──
    [NinjaScriptProperty] public bool   RequireImpulse      { get; set; }
    [NinjaScriptProperty] public bool   RequireFirstPullback{ get; set; }
    [NinjaScriptProperty, Range(1,20)]   public int    ImpulseLookback        { get; set; }
    [NinjaScriptProperty, Range(1,20)]   public int    ImpulseBreakoutLookback{ get; set; }
    [NinjaScriptProperty, Range(0.1,3.0)]public double ImpulseATRMultiplier   { get; set; }
    [NinjaScriptProperty, Range(0,10)]   public int    TouchToleranceTicks    { get; set; }
    [NinjaScriptProperty, Range(0.3,0.9)]public double MinCloseLocation       { get; set; }
    [NinjaScriptProperty, Range(0.1,1.0)]public double MinRiskATR             { get; set; }
    [NinjaScriptProperty, Range(1.0,4.0)]public double MaxRiskATR             { get; set; }
    [NinjaScriptProperty, Range(1,10)]   public int    SlopeLookback          { get; set; }

    // ── Indicators ───────────────────────────────────────────
    SMA f, m, s, b; ATR a;

    // ── VWAP accumulation ────────────────────────────────────
    double pv, vol, v;

    // ── Campaign state (unchanged) ───────────────────────────
    double stop, entry, risk, trail, day, buys, exits, fees,
           runCost, runExit, peak, trough;
    int    count, losses, dir, id, bar, start,
           filled, closed, pt, hit, runs, runClosed, serial;
    bool   pending, halt, ready, ticks, exitSent;
    Order  first, second; DateTime opened;
    string path;

    // ── Diagnostics state (NEW) ──────────────────────────────
    int  barsEvaluated, sessionBars, ordersSubmitted;
    bool warmupComplete;
    // Per-setup research counters [index 1..8]
    int[] scanQualified  = new int[9];
    int[] scanCandidates = new int[9];
    int[] scanRiskRej    = new int[9];
    // Last bar scan results cached for LogDiagRow
    bool[,] lastQual = new bool[9, 2];     // [setup, dir(0=long,1=short)]
    string[,] lastRej = new string[9, 2];  // rejection reason strings
    string lastDecision = "";
    // Per-reason rejection tallies (gate + per-setup filter), printed in session summary
    System.Collections.Generic.SortedDictionary<string,int> rejCounts =
        new System.Collections.Generic.SortedDictionary<string,int>();
    void Tally(string key) { int n; rejCounts.TryGetValue(key, out n); rejCounts[key] = n + 1; }

    double Point { get { return Instrument.MasterInstrument.PointValue; } }

    // =========================================================
    protected override void OnStateChange() {
        if (State == State.SetDefaults) {
            Name = "ESMarketStructurePullbackV3";
            Calculate                                      = Calculate.OnBarClose;
            EntriesPerDirection                            = 1;
            EntryHandling                                  = EntryHandling.UniqueEntries;
            StopTargetHandling                             = StopTargetHandling.PerEntryExecution;
            RealtimeErrorHandling                          = RealtimeErrorHandling.StopCancelClose;
            StartBehavior                                  = StartBehavior.WaitUntilFlat;
            IsExitOnSessionCloseStrategy                   = true;
            ExitOnSessionCloseSeconds                      = 30;
            BarsRequiredToTrade                            = 205;
            IncludeTradeHistoryInBacktest                  = true;
            IsInstantiatedOnEachOptimizationIteration      = true;
            // Toggles
            S1First21 = Longs = Shorts = ForwardOnly = Csv = Annotate = true;
            S2Momentum10 = S3Reclaim21 = S4VWAP50 = S5Recovery =
                S6Compression = S7Exhaustion = S8MeanReversion = false;
            // Execution
            ExpiryBars = 2; MaxLosses = 2; TradeSize = 2; TargetQty = 1;
            TargetR = 2; Runner = BreakEven = UseVWAP = Use200 = true;
            MaxTrades = 4; DailyLoss = 500; RiskCap = 0;
            // Research (NEW — defaults safe/off for discovery)
            ScanAll       = true;
            ShowDashboard = true;
            ShowNearMiss  = true;
            // S1 configurable — defaults reproduce original hardcoded behaviour
            RequireImpulse          = true;
            RequireFirstPullback    = true;
            ImpulseLookback         = 5;
            ImpulseBreakoutLookback = 10;
            ImpulseATRMultiplier    = 1.0;
            TouchToleranceTicks     = 0;
            MinCloseLocation        = 0.65;
            MinRiskATR              = 0.5;
            MaxRiskATR              = 1.5;
            SlopeLookback           = 5;
        }
        else if (State == State.DataLoaded) {
            f = SMA(10); m = SMA(21); s = SMA(50); b = SMA(200); a = ATR(14);
            path = Path.Combine(NinjaTrader.Core.Globals.UserDataDir,
                                Name + Guid.NewGuid().ToString("N"));
            LogRow("Signals",
                "time,campaign,setup,direction,trigger,stop,decision,sma10,sma21,sma50,sma200,vwap,atr");
            LogRow("Executions",
                "time,campaign,event,name,quantity,price,detail");
            LogRow("Trades",
                "opened,closed,campaign,setup,direction,qty,avgEntry,avgExit," +
                "stop,gross,fees,net,R,runnerGross,mfePoints,maePoints");
            LogRow("Diagnostics",
                "time,stratState,currentBar,sessionBar,warmup,inWindow,halted," +
                "open,high,low,close,sma10,sma21,sma50,sma200,vwap,atr14," +
                "longTrend,shortTrend," +
                "s1L,s1Lrej,s1S,s1Srej," +
                "s2L,s2Lrej,s2S,s2Srej," +
                "s3L,s3Lrej,s3S,s3Srej," +
                "s4L,s4Lrej,s4S,s4Srej," +
                "s5L,s5Lrej,s5S,s5Srej," +
                "s6L,s6Lrej,s6S,s6Srej," +
                "s7L,s7Lrej,s7S,s7Srej," +
                "s8L,s8Lrej,s8S,s8Srej," +
                "decision,tradeCount,lossStreak,dayPnL,riskRemaining");
            Print("ESMarketStructurePullbackV3 — DataLoaded bar=" + CurrentBar +
                  " CSV=" + path);
        }
        else if (State == State.Transition) {
            Print("ESMarketStructurePullbackV3 — Transition Historical->Realtime bar=" + CurrentBar);
        }
        else if (State == State.Realtime) {
            warmupComplete = true;
            Print("ESMarketStructurePullbackV3 — Realtime bar=" + CurrentBar + " warmup complete");
            if (!ForwardOnly) { halt = true; Print("Historical mode flag: halt set"); }
            else { day = 0; count = losses = 0; }
        }
        else if (State == State.Terminated) {
            PrintSessionSummary();
        }
    }

    // ── Logging helper ───────────────────────────────────────
    void LogRow(string file, params object[] values) {
        if (!Csv) return;
        try {
            File.AppendAllText(path + file + ".csv",
                string.Join(",", Array.ConvertAll(values, x =>
                    x is DateTime
                        ? ((DateTime)x).ToString("yyyy-MM-dd HH:mm:ss.fff")
                        : Convert.ToString(x, CultureInfo.InvariantCulture)
                            .Replace(',', ';'))) +
                Environment.NewLine);
        }
        // Diagnostics is observability only: a write failure (e.g. file open in Excel) must not halt trading
        catch (Exception e) { if (file != "Diagnostics") halt = true; Print(e.Message); }
    }

    // ── Direction helpers (unchanged) ─────────────────────────
    double H(int d, int i) { return d > 0 ? High[i]  : -Low[i];  }
    double L(int d, int i) { return -H(-d, i); }
    double C(int d, int i) { return d * Close[i]; }
    double Top(int d, int from, int n) {
        double x = double.MinValue;
        for (int j = from; j < from + n; j++) x = Math.Max(x, H(d, j));
        return x;
    }

    // ── Core signal detection ─────────────────────────────────
    // Trading path: wraps SignalCore (identical to original logic at default params)
    bool Signal(int k, int d, out double floor) {
        string rej; return SignalCore(k, d, out floor, out rej);
    }

    // Research path: same logic, also returns rejection reason for diagnostics
    bool SignalCore(int k, int d, out double floor, out string rejectionReason) {
        rejectionReason = "";
        double h = H(d,0), l = L(d,0), c = C(d,0), t = a[0];
        double x = d*f[0], y = d*m[0], z = d*s[0], w = d*v;
        floor = l;
        // S1-specific params apply to S1 only; other setups keep the original hardcoded values
        int lookback = Math.Min(k == 1 ? SlopeLookback : 5, CurrentBar);
        double minClose = k == 1 ? MinCloseLocation : 0.65;

        // Basic candle validity (MinCloseLocation configurable for S1, default 0.65 = original)
        if (h <= l || c < l + minClose * (h - l)) {
            rejectionReason = "CandleClose"; return false;
        }

        // ── S1 / S2: SMA pullback setups ──────────────────────
        if (k == 1 || k == 2) {
            double line   = k == 1 ? y : x;
            double tolPts = k == 1 ? TouchToleranceTicks * TickSize : 0;
            int    ibl    = k == 1 ? ImpulseBreakoutLookback : 10;
            double iam    = k == 1 ? ImpulseATRMultiplier : 1.0;
            bool trend = y > z
                && z > d * s[lookback]
                && y > d * m[lookback]
                && (!UseVWAP || c > w)
                && (!Use200  || c > d * b[0]);
            if (!trend || x <= y) { rejectionReason = "Trend";     return false; }
            if (l > line + tolPts || c <= line) { rejectionReason = "Touch";     return false; }
            if (h - l > 1.5 * t)               { rejectionReason = "CandleSize";return false; }
            if (k == 2 && (l <= y || x - y < 0.35*t)) { rejectionReason = "S2Gap"; return false; }

            int lb = k == 1 ? ImpulseLookback : 3;
            for (int j = 1; j <= lb; j++) {
                double refLine = d * (k == 1 ? m[j] : f[j]);
                // First-pullback guard: prior touch of the line
                if (L(d, j) <= refLine - tolPts) {
                    if (k == 1 && !RequireFirstPullback) continue; // skip; keep scanning
                    rejectionReason = "FirstPB"; return false;
                }
                // Qualifying impulse candle
                bool impulse = C(d, j) > Top(d, j + 1, ibl)
                    && C(d, j) >= d * m[j] + iam * a[j]
                    && C(d, j) >= L(d, j) + 0.7 * (H(d, j) - L(d, j));
                if (impulse) return true;              // found — qualify immediately
                floor = Math.Min(floor, L(d, j));
            }
            // Loop ended without an impulse
            if (k == 1 && !RequireImpulse) return true; // impulse not required
            rejectionReason = "Impulse"; return false;
        }

        // ── S3: SMA21 reclaim ─────────────────────────────────
        if (k == 3) {
            floor = -Top(-d, 0, 4);
            bool ok = z > d*s[5] && y > z && floor > z && c > y
                   && c > H(d,1) && C(d,1) < d*m[1] && (!UseVWAP || c > w);
            if (!ok) { rejectionReason = "S3Conditions"; return false; }
            return true;
        }

        // ── S4: VWAP/SMA50 reclaim ────────────────────────────
        if (k == 4) {
            if (Math.Abs(w-z) > 0.5*t || l > Math.Max(w,z) || c <= Math.Max(w,z)) {
                rejectionReason = "S4Level"; return false;
            }
            int weak = 0;
            for (int j = 2; j <= 7; j++) if (C(d,j) < Math.Min(w, d*s[j])) weak++;
            floor = Math.Min(l, L(d,1));
            bool ok4 = weak >= 4 && C(d,1) > Math.Max(w, d*s[1])
                    && C(d,1) > Top(d,2,3) && H(d,1)-L(d,1) >= a[1];
            if (!ok4) { rejectionReason = "S4Weak"; return false; }
            return true;
        }

        // ── S5: Failed recovery ───────────────────────────────
        if (k == 5) {
            floor = -Top(-d, 0, 4);
            bool ok5 = d*f[6] < d*m[6] && d*m[6] < d*s[6]
                    && C(d,2) > d*s[2] && C(d,2)-floor > 2*t
                    && l <= Math.Max(y,z) && c > Math.Max(y,z) && c > d*Open[0];
            if (!ok5) { rejectionReason = "S5Conditions"; return false; }
            return true;
        }

        // ── S6: Compression breakout ──────────────────────────
        if (k == 6) {
            double level = Top(d, 2, 8); int tight = 0;
            for (int j = 2; j <= 7; j++)
                if (Math.Max(f[j], Math.Max(m[j],s[j]))
                  - Math.Min(f[j], Math.Min(m[j],s[j])) < 0.75*a[j]) tight++;
            bool ok6 = tight >= 4 && C(d,1) > level && H(d,1)-L(d,1) >= 1.2*a[1]
                    && l <= level && c > level && c > Math.Max(x, Math.Max(y,z));
            if (!ok6) { rejectionReason = "S6Conditions"; return false; }
            return true;
        }

        // ── S7 / S8: shared prior-range pre-check ─────────────
        double prior = -Top(-d, 1, 8);
        if (l >= prior || c <= prior) { rejectionReason = "PriorRange"; return false; }

        // ── S7: Exhaustion reversal ───────────────────────────
        if (k == 7) {
            bool ok7 = l < y-2*t && l < w && c > H(d,1) && c > x;
            if (!ok7) { rejectionReason = "S7Conditions"; return false; }
            return true;
        }

        // ── S8: Mean reversion ────────────────────────────────
        int crosses = 0;
        for (int j = 0; j < 15; j++) if ((f[j]-m[j])*(f[j+1]-m[j+1]) < 0) crosses++;
        bool ok8 = crosses >= 2 && Math.Abs(s[0]-s[5]) < 0.4*t
                && l < w-1.5*t && w-h-TickSize >= 1.5*(h-l+2*TickSize);
        if (!ok8) { rejectionReason = "S8Conditions"; return false; }
        return true;
    }

    // ── Order helpers (unchanged) ─────────────────────────────
    bool Working(Order o) {
        return o != null
            && o.OrderState != OrderState.Cancelled
            && o.OrderState != OrderState.Filled
            && o.OrderState != OrderState.Rejected;
    }
    void CancelEntries() {
        if (Working(first))  CancelOrder(first);
        if (Working(second)) CancelOrder(second);
    }

    // ── Event handlers (unchanged) ────────────────────────────
    protected override void OnOrderUpdate(Order o, double limit, double trigger,
        int quantity, int done, double average,
        OrderState status, DateTime time, ErrorCode error, string comment) {
        if (o.Name == "PT")  first  = o;
        if (o.Name == "Run") second = o;
        LogRow("Executions", time, serial, status, o.Name, quantity,
               trigger != 0 ? trigger : limit, error + " " + comment);
        if (status == OrderState.Rejected || error != ErrorCode.NoError) {
            halt = true; Print("V3 halted: " + error + comment);
        }
    }

    protected override void OnMarketData(MarketDataEventArgs e) {
        if (e.MarketDataType != MarketDataType.Last || filled <= closed) return;
        double p = dir * e.Price;
        peak   = Math.Max(peak, p);
        trough = Math.Min(trough, p);
        ticks  = true;
    }

    protected override void OnExecutionUpdate(Execution ex, string executionId,
        double price, int q, MarketPosition side, string orderId, DateTime time) {
        var o = ex.Order;
        if (o == null) { halt = true; Print("Unmapped execution: reconcile account"); return; }
        LogRow("Executions", time, serial, "Fill", o.Name, q, price, executionId);
        if (!pending) { halt = true; Print("Unexpected fill: reconcile account"); return; }
        fees += ex.Commission;
        if (o.Name == "PT" || o.Name == "Run") {
            if (filled == 0) { opened = time; count++; peak = trough = dir * price; }
            filled += q; buys += price * q;
            if (o.Name == "Run") { runs += q; runCost += price * q; }
        } else {
            closed += q; exits += price * q;
            if (o.FromEntrySignal == "Run") { runClosed += q; runExit += price * q; }
            if (o.FromEntrySignal == "PT" && o.OrderType == OrderType.Limit) hit += q;
            if (filled < TradeSize) CancelEntries();
        }
        peak   = Math.Max(peak, dir * price);
        trough = Math.Min(trough, dir * price);
        if (closed > filled || filled > TradeSize) { halt = true; Print("Quantity mismatch"); return; }
        if (closed == filled) {
            double gross = dir*(exits-buys)*Point, net = gross-fees,
                   avg   = buys/filled,
                   r     = Math.Abs(avg-stop)*filled*Point;
            day    += net;
            losses  = net < 0 ? losses + 1 : 0;
            LogRow("Trades", opened, time, serial, id, dir, filled, avg,
                   exits/closed, stop, gross, fees, net,
                   r > 0 ? net/r : double.NaN,
                   runs == runClosed ? dir*(runExit-runCost)*Point : double.NaN,
                   ticks ? peak - dir*avg    : double.NaN,
                   ticks ? dir*avg - trough  : double.NaN);
            if (filled < TradeSize) { halt = true; Print("Incomplete campaign: inspect before restart"); }
            return;
        }
        if (!ready && hit == pt && runs == TradeSize-pt && runs > runClosed) {
            ready = true;
            if (BreakEven) Tighten(dir*runCost/runs, price);
        }
    }

    void Tighten(double signed, double last) {
        if (exitSent) return;
        double p = Instrument.MasterInstrument.RoundToTickSize(dir * signed);
        if (dir * p <= trail) return;
        double quote = State == State.Realtime
            ? (dir > 0 ? GetCurrentBid() : GetCurrentAsk()) : last;
        if (quote <= 0 || dir*p >= dir*quote) {
            exitSent = true;
            if (dir > 0) ExitLong("TrailExit","Run"); else ExitShort("TrailExit","Run");
            return;
        }
        trail = dir * p;
        SetStopLoss("Run", CalculationMode.Price, p, false);
    }

    bool Window() {
        int n = ToTime(Time[0]);
        return StartHHmmss == EndHHmmss
            || (StartHHmmss < EndHHmmss
                ? n >= StartHHmmss && n < EndHHmmss
                : n >= StartHHmmss || n < EndHHmmss);
    }

    // =========================================================
    protected override void OnBarUpdate() {
        bool reset = Bars.IsFirstBarOfSession || CurrentBar == 0;
        if (reset) {
            if (sessionBars > 0) PrintSessionSummary();
            pv = vol = day = 0; start = CurrentBar;
            count = losses = sessionBars = barsEvaluated = ordersSubmitted = 0;
            for (int i = 0; i < 9; i++) {
                scanQualified[i] = scanCandidates[i] = scanRiskRej[i] = 0;
            }
            rejCounts.Clear();
        }
        pv  += Volume[0] * (High[0] + Low[0] + Close[0]) / 3;
        vol += Volume[0];
        if (vol <= 0) return;
        v = pv / vol;

        bool wup      = CurrentBar >= 205 && a[0] > 0;
        bool inWindow = Window();
        bool cutoff   = reset || Bars.IsLastBarOfSession || !inWindow;
        if (wup) { sessionBars++; barsEvaluated++; }
        // Original gate: if(CurrentBar<205||a[0]<=0||(ForwardOnly&&State==State.Historical))return;
        bool histBlocked = ForwardOnly && State == State.Historical;
        bool gate        = wup && !histBlocked;

        // ── Campaign management (logic unchanged; runs only past the original gate) ──
        if (pending && gate) {
            if (cutoff || halt || CurrentBar - bar >= ExpiryBars || L(dir,0) <= dir*stop)
                CancelEntries();
            if (filled > closed) {
                if (ready && runs > runClosed) Tighten(dir*f[0]-TickSize, Close[0]);
                UpdateDashboard(wup, inWindow, "IN TRADE");
                return;
            }
            if (Working(first) || Working(second) ||
                Position.MarketPosition != MarketPosition.Flat) {
                UpdateDashboard(wup, inWindow, "PENDING FILL");
                return;
            }
            if ((first == null || (TradeSize > pt && second == null)) && filled == 0) {
                halt = true; Print("Missing entry acknowledgement");
            }
            pending = false;
            return;   // ← original behaviour: never fall into scan on the closing bar
        }

        bool canTrade = !halt && !cutoff && gate && !pending
            && CurrentBar - start >= 8
            && Position.MarketPosition == MarketPosition.Flat
            && count < MaxTrades && losses < MaxLosses && day > -DailyLoss;

        // ── Per-bar scan (all 8 setups, both directions) ───────
        if (wup) {
            bool[] tradeable = { false,
                S1First21, S2Momentum10, S3Reclaim21, S4VWAP50,
                S5Recovery, S6Compression, S7Exhaustion, S8MeanReversion };

            // Clear scan cache
            for (int k = 1; k <= 8; k++)
                for (int di = 0; di < 2; di++) {
                    lastQual[k,di] = false; lastRej[k,di] = "";
                }

            // Determine block reason if can't trade
            string blockReason = "";
            if (!canTrade) {
                if      (halt)              blockReason = "Halted";
                else if (!wup)              blockReason = "Warmup";
                else if (histBlocked)       blockReason = "HistoricalForwardOnly";
                else if (pending)           blockReason = "Pending";
                else if (cutoff&&!inWindow) blockReason = "OutOfWindow";
                else if (cutoff)            blockReason = "Cutoff";
                else if (CurrentBar-start<8) blockReason = "SessionOpen<8bars";
                else if (Position.MarketPosition != MarketPosition.Flat) blockReason = "InPosition";
                else if (count>=MaxTrades)  blockReason = "MaxTrades";
                else if (losses>=MaxLosses) blockReason = "MaxLosses";
                else if (day<=-DailyLoss)   blockReason = "DailyLoss";
                else                        blockReason = "Skip";
                Tally("Gate:" + blockReason);
            }

            bool submitted = false;
            for (int k = 1; k <= 8 && !submitted; k++) {
                bool scanThis = tradeable[k] || ScanAll;
                if (!scanThis) continue;

                for (int d = 1; d >= -1; d -= 2) {
                    if (d > 0 && !Longs)  continue;
                    if (d < 0 && !Shorts) continue;
                    int di = d > 0 ? 0 : 1;

                    double bottom; string rej;
                    bool qual = SignalCore(k, d, out bottom, out rej);
                    lastQual[k,di] = qual;
                    lastRej[k,di]  = rej;

                    // Research counters (regardless of trading eligibility)
                    if (qual) scanQualified[k]++;
                    else    { scanCandidates[k]++; Tally("S" + k + (d>0?"L":"S") + ":" + rej); }

                    if (!qual) continue;

                    double e    = H(d,0) + TickSize;
                    double r    = e - bottom + TickSize;
                    double cost = r * Point * TradeSize;
                    double minR = k == 1 ? MinRiskATR : 0.5, maxR = k == 1 ? MaxRiskATR : 1.5;
                    string reason = (r < minR*a[0] || r > maxR*a[0]) ? "ATR"
                                  : (RiskCap > 0 && cost > RiskCap)              ? "RiskCap"
                                  : (cost > DailyLoss + day)                     ? "DailyBudget"
                                                                                  : "Submit";

                    if (reason != "Submit") { scanRiskRej[k]++; Tally("S" + k + (d>0?"L":"S") + ":Risk" + reason); }

                    // Near-miss annotation for research-only setups
                    bool researchOnly = !tradeable[k] && ScanAll;
                    if (researchOnly && ShowNearMiss && ChartControl != null) {
                        string tag = "NM" + k + (d>0?"L":"S") + CurrentBar;
                        Draw.Diamond(this, tag, false, 0,
                            d>0 ? Low[0] - 3*TickSize : High[0] + 3*TickSize,
                            Brushes.DodgerBlue);
                    }

                    // Skip order submission if not tradeable or can't trade
                    if (!tradeable[k] || !canTrade) continue;

                    // Log signal (tradeable enabled setup)
                    LogRow("Signals", Time[0], ++serial, k, d, d*e, d*(bottom-TickSize),
                           reason, f[0], m[0], s[0], b[0], v, a[0]);

                    if (reason != "Submit" || halt) {
                        // Near-miss: qualified but risk-rejected on a tradeable setup
                        if (ShowNearMiss && ChartControl != null) {
                            string tag = "RM" + k + (d>0?"L":"S") + CurrentBar;
                            Draw.Diamond(this, tag, false, 0,
                                d>0 ? Low[0] - 3*TickSize : High[0] + 3*TickSize,
                                Brushes.Orange);
                        }
                        continue;
                    }

                    // ── Submit order (logic unchanged) ─────────────
                    dir = d; id = k; entry = d*e; stop = d*(bottom-TickSize);
                    trail = d*stop; risk = r; bar = CurrentBar;
                    pt = Runner ? Math.Min(TargetQty, TradeSize) : TradeSize;
                    filled = closed = hit = runs = runClosed = 0;
                    buys = exits = fees = runCost = runExit = 0;
                    ready = ticks = exitSent = false; first = second = null; pending = true;
                    double targetTicks = Math.Max(1, Math.Round(TargetR*risk/TickSize));
                    ordersSubmitted++;

                    if (Annotate && ChartControl != null)
                        Draw.Text(this, "V3" + serial,
                            "S"+id+" E "+entry+" SL "+stop+
                            " PT "+(entry+d*targetTicks*TickSize)+
                            " Run "+(TradeSize-pt), 0, stop);

                    if (ShowNearMiss && ChartControl != null) {
                        if (d > 0) Draw.ArrowUp(this,  "ENT"+serial, false, 0,
                                       Low[0]  - 2*TickSize, Brushes.Lime);
                        else       Draw.ArrowDown(this, "ENT"+serial, false, 0,
                                       High[0] + 2*TickSize, Brushes.Red);
                    }

                    SetStopLoss("PT",   CalculationMode.Price, stop, false);
                    SetProfitTarget("PT", CalculationMode.Ticks, targetTicks);
                    if (TradeSize > pt)
                        SetStopLoss("Run", CalculationMode.Price, stop, false);
                    if (d > 0) EnterLongStopMarket(0,  true, pt, entry, "PT");
                    else       EnterShortStopMarket(0, true, pt, entry, "PT");
                    if (!halt && TradeSize > pt && closed == 0) {
                        if (d > 0) EnterLongStopMarket(0,  true, TradeSize-pt, entry, "Run");
                        else       EnterShortStopMarket(0, true, TradeSize-pt, entry, "Run");
                    }
                    lastDecision = "Submit_S" + k + (d>0?"L":"S");
                    submitted = true;
                    break;
                }
            }

            if (!submitted)
                lastDecision = canTrade ? (blockReason.Length > 0 ? blockReason : "NoSetup")
                                        : blockReason;

            // ── Diagnostics CSV row ────────────────────────────
            if (Csv) LogDiagRow(wup, inWindow);

            // ── On-chart dashboard ─────────────────────────────
            UpdateDashboard(wup, inWindow, lastDecision);
        }
        else UpdateDashboard(wup, inWindow, "Warmup");
    }

    // ── Bar-by-bar diagnostics logging ───────────────────────
    void LogDiagRow(bool wup, bool inWindow) {
        bool lTrend = wup && m[0]>s[0] && s[0]>s[Math.Min(SlopeLookback,CurrentBar)];
        bool sTrend = wup && m[0]<s[0] && s[0]<s[Math.Min(SlopeLookback,CurrentBar)];
        var cols = new System.Collections.Generic.List<object> {
            Time[0], State.ToString(), CurrentBar, sessionBars,
            wup?1:0, inWindow?1:0, halt?1:0,
            Open[0], High[0], Low[0], Close[0],
            f[0], m[0], s[0], b[0], v, a[0],
            lTrend?1:0, sTrend?1:0
        };
        for (int k = 1; k <= 8; k++) {
            cols.Add(lastQual[k,0]?1:0); cols.Add(lastRej[k,0]);
            cols.Add(lastQual[k,1]?1:0); cols.Add(lastRej[k,1]);
        }
        cols.Add(lastDecision);
        cols.Add(count); cols.Add(losses);
        cols.Add(day.ToString("F2", CultureInfo.InvariantCulture));
        cols.Add((DailyLoss+day).ToString("F2", CultureInfo.InvariantCulture));
        LogRow("Diagnostics", cols.ToArray());
    }

    // ── On-chart dashboard ────────────────────────────────────
    void UpdateDashboard(bool wup, bool inWindow, string decision) {
        if (!ShowDashboard || ChartControl == null) return;
        try {
            string status = halt ? "HALTED"
                : !wup        ? "WARMUP"
                : !inWindow   ? "OUT OF WINDOW"
                : "MONITORING";
            string trend = (wup && m[0]>s[0]) ? "BULL" : (wup && m[0]<s[0]) ? "BEAR" : "MIXED";

            var sb = new StringBuilder();
            sb.AppendLine("┌─ ESPullbackV3 ─────────────────┐");
            Line(sb, "Status", status);
            Line(sb, "Mode",   State.ToString());
            Line(sb, "Bars",   CurrentBar.ToString());
            Line(sb, "Warmup", wup ? "COMPLETE" : "PENDING (" + CurrentBar + "/205)");
            sb.AppendLine("├────────────────────────────────┤");
            Line(sb, "SMA10",  wup ? f[0].ToString("F2") : "...");
            Line(sb, "SMA21",  wup ? m[0].ToString("F2") : "...");
            Line(sb, "SMA50",  wup ? s[0].ToString("F2") : "...");
            Line(sb, "SMA200", wup ? b[0].ToString("F2") : "...");
            Line(sb, "VWAP",   vol>0 ? v.ToString("F2") : "...");
            Line(sb, "ATR14",  wup ? a[0].ToString("F2") : "...");
            sb.AppendLine("├────────────────────────────────┤");
            Line(sb, "Trend",  trend);
            Line(sb, "VWAP F", UseVWAP&&wup ? (Close[0]>v?"PASS":"FAIL") : "OFF");
            Line(sb, "200 F",  Use200&&wup  ? (Close[0]>b[0]?"PASS":"FAIL") : "OFF");
            sb.AppendLine("├────────────────────────────────┤");
            Line(sb, "Trades", count + " / " + MaxTrades);
            Line(sb, "P&L",   "$" + day.ToString("F0"));
            Line(sb, "Risk",  "$" + (DailyLoss+day).ToString("F0") + " remain");
            Line(sb, "Losses", losses + " / " + MaxLosses);
            sb.AppendLine("├────────────────────────────────┤");
            Line(sb, "Block",  decision);
            // S1 quick filter status from last bar
            if (wup) {
                string s1LR = lastRej[1,0].Length > 0 ? lastRej[1,0] : (lastQual[1,0]?"PASS":"?");
                string s1SR = lastRej[1,1].Length > 0 ? lastRej[1,1] : (lastQual[1,1]?"PASS":"?");
                Line(sb, "S1 L",  s1LR);
                Line(sb, "S1 S",  s1SR);
            }
            sb.Append("└────────────────────────────────┘");

            Draw.TextFixed(this, "V3Dash", sb.ToString(), TextPosition.TopRight,
                Brushes.WhiteSmoke, new SimpleFont("Courier New", 9),
                Brushes.Transparent, Brushes.Black, 80);
        }
        catch { /* ignore render errors */ }
    }

    static void Line(StringBuilder sb, string label, string value) {
        string text = "│ " + (label + ":").PadRight(8) + " " + value;
        if (text.Length < 35) text = text.PadRight(34);
        sb.AppendLine(text.Substring(0, Math.Min(text.Length, 34)) + " │");
    }

    // ── End-of-session summary ────────────────────────────────
    void PrintSessionSummary() {
        if (barsEvaluated == 0) return;
        string[] names = { "", "S1-SMA21PB","S2-Momentum","S3-Reclaim21","S4-VWAP50",
                               "S5-Recovery","S6-Compress","S7-Exhaust","S8-MeanRev" };
        var sb = new StringBuilder();
        sb.AppendLine("=================================================");
        sb.AppendLine("ESMarketStructurePullbackV3 — Session Summary");
        sb.AppendLine("=================================================");
        sb.AppendLine("Bars Evaluated  : " + barsEvaluated);
        sb.AppendLine("Orders Submitted: " + ordersSubmitted);
        sb.AppendLine("Trades Completed: " + count);
        sb.AppendLine("Realized P&L    : $" + day.ToString("F2"));
        sb.AppendLine("-------------------------------------------------");
        sb.AppendLine("Setup  NotQualified  Qualified  RiskRej");
        for (int k = 1; k <= 8; k++) {
            sb.AppendLine(string.Format("  {0,-14}  {1,3}        {2,3}        {3,3}",
                names[k], scanCandidates[k], scanQualified[k], scanRiskRej[k]));
        }
        sb.AppendLine("-------------------------------------------------");
        sb.AppendLine("Rejection counts by reason (Gate:* = bar blocked; S#L/S:* = setup filter):");
        foreach (var kv in rejCounts)
            sb.AppendLine(string.Format("  {0,-32} {1,6}", kv.Key, kv.Value));
        sb.AppendLine("=================================================");
        Print(sb.ToString());
        barsEvaluated = 0;  // reset so we don't double-print
    }
}
}
