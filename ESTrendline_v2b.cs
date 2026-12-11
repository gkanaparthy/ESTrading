// ESTrendline_v2b.cs
// NinjaTrader 8 Strategy — Tori trendline, modified (v2b). SIM ONLY. 1 contract.
// ----
// Built Dec 9, 2026 from ESTrendline_v1.cs (Tori). NOT a fresh build: v2b keeps
// Tori's swing detection, line chaining, zero-intersection rule and RTH session,
// and changes the entry, stop, target and exit rules per Gautham's Dec 9 calls.
// Uploaded to GitHub Dec 9, 2026 on his instruction. Do NOT modify v1 or ESTrendline_v2.cs
// (v2 is a different, drawing-only rebuild).
// Extended-hours mode added Dec 9, 2026 (AllowExtendedHours, default false):
// entries outside 08:30-14:55 and flatten at the 16:00 ETH close instead of
// 15:00. Requires an ETH session template on the chart. RTH behaviour unchanged
// when the toggle is off (the Dec 9 backtest, 268 trades, was RTH-only).
// Skip logging expanded Dec 11, 2026 (logging only, no behaviour change):
// [SKIP]/[BREAK]/[PENDING]/[ENTRY] lines carry a timestamp and close price,
// and upstream rejections now log once per line per reason (LINE_INVALID,
// LINE_CONSUMED, LINE_TOO_YOUNG, DUAL_BREAK, BLOCKED_*), with matching
// counters in the [SUMMARY] line.
//
// Dec 9 decisions (full log: tori-modifications-proposal-2026-12-09.md):
//  - 5-minute bars (set on the chart, not in code). HTF filter removed.
//  - Breaks only (BreaksOnly). No bounce entries. No safety line at all.
//  - Zero touches: a line is tradable the moment its 2 anchors print, subject
//    to MinBarsFromFirstTouch (5) bars after anchor B (re-keyed from FirstTouchBar).
//  - SwingStrength stays 3. Zero-intersection stays strict (a candle cutting
//    through the line kills it). Slope check unchanged (already near-zero).
//  - Confirmation candle: after a break, the next candle must open AND close
//    beyond the line (a wick crossing does not invalidate it). Enter at the next
//    open. If it closes back inside, the pending break is cancelled.
//  - Strong-break exception: a break candle closing >= StrongBreakPoints (4.0)
//    beyond the line is its own confirmation; enter at the next open.
//  - Break-candle stop: hard stop = break candle extreme +/- 1 tick
//    (HardStopBufferTicks = 1). If that risk is more than MaxStopLoss
//    (HardStopMaxTicks = 40 ticks = 10 points), use the confirmation candle
//    extreme instead. If both are beyond 10 points, NO TRADE. Strong-break with
//    no confirmation candle and a break stop beyond 10 points: NO TRADE.
//    HardStopMaxTicks is REUSED from v1 but its behaviour changes: v1 CAPPED the
//    stop at the max distance and still took the trade; v2b SKIPS the trade.
//  - Target 2R, subject to the Key levels cap. Breakeven at 1R.
//  - Key levels filter: pre-market high/low (03:00-08:30 CT), yesterday's
//    high/low, day's high/low, Gann Square-of-Nine diagonals, Daily VWAP,
//    Weekly VWAP, and recent swing high/low behind UseSwingHighLowLevels
//    (default false). Nearest level within 1R of entry blocks the trade;
//    nearest level at 1-2R caps the target there; at or beyond 2R the target
//    stays 2R. The broken line's own Anchor 2 is excluded from the filter.
//  - ALL risk gates removed: no RR gate, no max trades/session, no news
//    blackout, no daily loss limit, no ATR volatility filter, no dollar-risk cap.
//    Add them back one by one as needed.
//  - Dead parameters removed (retest, touch, HTF, gates, safety-stop cap, ATR
//    target, bounce, partials, MinBarsBetweenTouches, ATR filter,
//    PreferDominantTrendline). Exits are stop or target only.
//  - Backtest basis (Dec 3 v1 run for comparison): MES, Jan 1-Dec 2, 2026,
//    128 trades, net +$954.05, PF 1.26. v2b runs on 5-min bars, same window.
// ----
// NOTE: NinjaTrader compilation cannot be verified on this machine. Places
// where NT8 API behaviour is assumed are marked [NT8-VERIFY] in comments.
// ----
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Windows.Media;
using NinjaTrader.Cbi;
using NinjaTrader.Data;
using NinjaTrader.NinjaScript;
using NinjaTrader.NinjaScript.DrawingTools;
using NinjaTrader.NinjaScript.Indicators;
using NinjaTrader.Gui;


namespace NinjaTrader.NinjaScript.Strategies
{
    public class ESTrendline_v2b : Strategy
    {
        #region Models
        private struct SwingPoint
        {
            public int BarIndex;
            public double Price;
            public DateTime Time;
            public bool IsHigh;

            public SwingPoint(int barIndex, double price, DateTime time, bool isHigh)
            {
                BarIndex = barIndex;
                Price = price;
                Time = time;
                IsHigh = isHigh;
            }
        }

        private class TrendLineModel
        {
            public bool IsUptrend;
            public SwingPoint A;
            public SwingPoint B;
            public bool IsValid;
            public bool IsConsumed;

            public TrendLineModel(bool isUptrend, SwingPoint a, SwingPoint b)
            {
                IsUptrend = isUptrend;
                A = a;
                B = b;
                IsValid = true;
                IsConsumed = false;
            }

            public double Slope
            {
                get
                {
                    int dx = B.BarIndex - A.BarIndex;
                    if (dx == 0) return 0;
                    return (B.Price - A.Price) / dx;
                }
            }

            public double ValueAtBar(int absBar)
            {
                return A.Price + Slope * (absBar - A.BarIndex);
            }

            public string Key
            {
                get
                {
                    string side = IsUptrend ? "UP" : "DN";
                    return side + "_" + A.BarIndex + "_" + B.BarIndex;
                }
            }
        }
        #endregion

        #region Constants
        private const string TagUp = "ESTrendline_v2b.UpTrend";
        private const string TagDn = "ESTrendline_v2b.DownTrend";
        private const string TagUpCont = "ESTrendline_v2b.UpCont";
        private const string TagDnCont = "ESTrendline_v2b.DnCont";
        private const string TagUpParent = "ESTrendline_v2b.UpParent";
        private const string TagDnParent = "ESTrendline_v2b.DnParent";
        #endregion

        #region Gann Square-of-Nine levels
        // Square-of-Nine diagonal numbers. For n = 1..448: odd n -> n^2,
        // even n -> n^2 + 1. Ported from ESCombinedVWAPSimWideNonA.cs
        // (BuildGannLevels). Reproduces the indicator's 448-level list
        // exactly (1, 5, 9, 17, 25, ..., 200705).
        private static readonly double[] GannLevels = BuildGannLevels();

        private static double[] BuildGannLevels()
        {
            double[] levels = new double[448];
            for (int n = 1; n <= 448; n++)
            {
                double sq = (double)n * n;
                levels[n - 1] = (n % 2 == 1) ? sq : sq + 1.0;
            }
            return levels;
        }
        #endregion

        #region State
        private readonly List<SwingPoint> pivotHighs = new List<SwingPoint>();
        private readonly List<SwingPoint> pivotLows = new List<SwingPoint>();

        private TrendLineModel uptrendLine;
        private TrendLineModel downtrendLine;

        // Trendline chaining (A->B, B->C, C->D...). We keep all active segments for now.
        private readonly List<TrendLineModel> uptrendSegments = new List<TrendLineModel>();
        private readonly List<TrendLineModel> downtrendSegments = new List<TrendLineModel>();

        // Pending break state (confirmation candle flow).
        private int pendingBreakDir; // +1 long, -1 short, 0 none
        private int pendingBreakBar;
        private int pendingBreakAnchorBar;
        private double pendingBreakAnchorPrice;
        private double pendingBreakSlope;
        private double pendingBreakLow;   // break candle low
        private double pendingBreakHigh;  // break candle high
        private int pendingBreakBBar;     // broken line's Anchor 2 bar index (excluded from Key levels)
        private bool pendingBreakStrong;  // break candle closed >= StrongBreakPoints beyond the line
        private double pendingConfirmLow;  // confirmation candle low (NaN when none / strong break)
        private double pendingConfirmHigh; // confirmation candle high (NaN when none / strong break)

        // Active trade state.
        private string activeEntrySignal;
        private double entryPrice;
        private double entryTargetPrice;
        private double initialRiskTicks;
        private bool breakevenMoved;
        private double currentHardStop;

        private readonly HashSet<string> consumedLineKeys = new HashSet<string>();

        private bool rthGapCheckDone;

        // Key levels state.
        private double dailyCumPV;
        private double dailyCumV;
        private double dailyVwapValue = double.NaN;
        private double weeklyCumPV;
        private double weeklyCumV;
        private double weeklyVwapValue = double.NaN;
        private bool weeklySeeded;
        // 03:00-03:00 CT day clock (spec session). Bars 00:00-03:00 belong to the
        // previous day's 03:00-03:00 session.
        private DateTime currentKeyDay = DateTime.MinValue;
        private double dayHigh = double.NaN;
        private double dayLow = double.NaN;
        private double priorDayHigh = double.NaN;
        private double priorDayLow = double.NaN;
        private double yesterdayHigh = double.NaN;
        private double yesterdayLow = double.NaN;
        private double premarketHigh = double.NaN;
        private double premarketLow = double.NaN;

        // Backtest diagnostic counters (printed on State.Terminated).
        private int skipKeyLevelBlockCount;
        private int skipMaxStopExceededCount;
        private int skipConfirmFailCount;
        private int skipOtherCount;
        // Upstream rejection counters: breaks that never became a pending
        // break. Counted once per line per reason, matching the log lines.
        private int skipLineInvalidCount;
        private int skipLineConsumedCount;
        private int skipLineTooYoungCount;
        private int skipDualBreakCount;
        private int skipBlockedCount;
        private readonly HashSet<string> loggedRejections = new HashSet<string>();
        #endregion

        #region Parameters
        [NinjaScriptProperty]
        [Range(2, 10)]
        [Display(Name = "SwingStrength", GroupName = "1. Structure", Order = 1)]
        public int SwingStrength { get; set; }

        [NinjaScriptProperty]
        [Range(50, 1000)]
        [Display(Name = "MaxSwingLookback", GroupName = "1. Structure", Order = 2)]
        public int MaxSwingLookback { get; set; }

        [NinjaScriptProperty]
        [Range(1, 20)]
        [Display(Name = "MinSwingDiffTicks", GroupName = "1. Structure", Order = 3)]
        public int MinSwingDiffTicks { get; set; }

        [NinjaScriptProperty]
        [Range(1, 300)]
        [Display(Name = "MinBarsFromFirstTouch", GroupName = "1. Structure", Order = 4)]
        public int MinBarsFromFirstTouch { get; set; }

        // Breaks-only mode. The bounce entry path (TryBounceEntry / IsValidBounce)
        // was removed entirely in v2b per the Dec 9 parameter audit, so this flag
        // currently has no code path to gate: v2b is always breaks-only. It is
        // kept as a documented toggle for the design; setting it false does NOT
        // re-enable bounces (that would need the bounce + safety-line machinery).
        [NinjaScriptProperty]
        [Display(Name = "BreaksOnly", GroupName = "2. Entries", Order = 1)]
        public bool BreaksOnly { get; set; }

        [NinjaScriptProperty]
        [Range(0.5, 20.0)]
        [Display(Name = "StrongBreakPoints", GroupName = "2. Entries", Order = 2)]
        public double StrongBreakPoints { get; set; }

        [NinjaScriptProperty]
        [Display(Name = "UseSwingHighLowLevels", GroupName = "2. Entries", Order = 3)]
        public bool UseSwingHighLowLevels { get; set; }

        [NinjaScriptProperty]
        [Range(0, 235959)]
        [Display(Name = "SessionStart", GroupName = "2. Entries", Order = 4)]
        public int SessionStart { get; set; }

        [NinjaScriptProperty]
        [Range(0, 235959)]
        [Display(Name = "SessionEndNoNewEntries", GroupName = "2. Entries", Order = 5)]
        public int SessionEndNoNewEntries { get; set; }

        // Extended-hours mode (added Dec 9, 2026). When true, entries are allowed
        // outside the RTH window (SessionStart-SessionEndNoNewEntries) so the
        // strategy can trade after hours on an ETH chart, and positions flatten
        // at the 16:00 ETH close instead of SessionClose. SessionStart stays
        // 08:30 so the RTH gap check and warmup stay anchored there. The 16:00
        // flatten matters because ResetSessionState wipes trade state at 17:00
        // when the new ETH session starts, so no position may be open across 17:00.
        // Chart must use an ETH session template (CME US Index Futures ETH) or
        // there are no after-hours bars to trade on.
        [NinjaScriptProperty]
        [Display(Name = "AllowExtendedHours", GroupName = "2. Entries", Order = 6)]
        public bool AllowExtendedHours { get; set; }

        [NinjaScriptProperty]
        [Range(0, 20)]
        [Display(Name = "HardStopBufferTicks", GroupName = "3. Exits", Order = 1)]
        public int HardStopBufferTicks { get; set; }

        [NinjaScriptProperty]
        [Range(4, 80)]
        [Display(Name = "HardStopMaxTicks", GroupName = "3. Exits", Order = 2)]
        public int HardStopMaxTicks { get; set; }

        [NinjaScriptProperty]
        [Range(0, 20)]
        [Display(Name = "BreakevenBufferTicks", GroupName = "3. Exits", Order = 3)]
        public int BreakevenBufferTicks { get; set; }

        [NinjaScriptProperty]
        [Range(0, 235959)]
        [Display(Name = "SessionClose", GroupName = "3. Exits", Order = 4)]
        public int SessionClose { get; set; }

        [NinjaScriptProperty]
        [Display(Name = "EnableLogs", GroupName = "4. Debug", Order = 1)]
        public bool EnableLogs { get; set; }

        [NinjaScriptProperty]
        [Display(Name = "ShowLinesOnChart", GroupName = "4. Debug", Order = 2)]
        public bool ShowLinesOnChart { get; set; }

        [NinjaScriptProperty]
        [Display(Name = "ShowContinuationLines", GroupName = "4. Debug", Order = 3)]
        public bool ShowContinuationLines { get; set; }
        #endregion

        #region NinjaScript lifecycle
        protected override void OnStateChange()
        {
            if (State == State.SetDefaults)
            {
                Name = "ESTrendline_v2b";
                Description = "Tori trendline modified Dec 9, 2026 (v2b, SIM, 5-min bars, 1 contract): breaks only, no HTF, confirmation candle + 4pt strong-break bypass, break-candle hard stop, no safety line, Key levels filter, 2R target, breakeven at 1R, no risk gates.";
                Calculate = Calculate.OnBarClose;
                IsExitOnSessionCloseStrategy = false;
                EntriesPerDirection = 1;
                EntryHandling = EntryHandling.AllEntries;
                BarsRequiredToTrade = 60;
                DefaultQuantity = 1;

                SwingStrength = 3;
                MaxSwingLookback = 200;
                MinSwingDiffTicks = 4;
                // Re-keyed in v2b: bars after anchor B prints (was: bars after first touch).
                MinBarsFromFirstTouch = 5;

                BreaksOnly = true;
                StrongBreakPoints = 4.0;
                UseSwingHighLowLevels = false;
                SessionStart = 83000;
                SessionEndNoNewEntries = 145500;
                AllowExtendedHours = false;

                HardStopBufferTicks = 1;
                // Reused from v1 as the MaxStopLoss cap (10 points = 40 ticks).
                // Behaviour change: v1 CAPPED the stop and still traded; v2b SKIPS the trade.
                HardStopMaxTicks = 40;
                BreakevenBufferTicks = 2;
                SessionClose = 150000;

                EnableLogs = true;
                ShowLinesOnChart = true;
                ShowContinuationLines = true;
            }
            else if (State == State.DataLoaded)
            {
                skipKeyLevelBlockCount = 0;
                skipMaxStopExceededCount = 0;
                skipConfirmFailCount = 0;
                skipOtherCount = 0;
                skipLineInvalidCount = 0;
                skipLineConsumedCount = 0;
                skipLineTooYoungCount = 0;
                skipDualBreakCount = 0;
                skipBlockedCount = 0;
                ResetSessionState();
            }
            else if (State == State.Terminated)
            {
                if (EnableLogs)
                    Log2($"[SUMMARY] Skips: KEY_LEVEL_BLOCK={skipKeyLevelBlockCount}, MAX_STOP_EXCEEDED={skipMaxStopExceededCount}, CONFIRM_FAIL={skipConfirmFailCount}, OTHER={skipOtherCount}, LINE_INVALID={skipLineInvalidCount}, LINE_CONSUMED={skipLineConsumedCount}, LINE_TOO_YOUNG={skipLineTooYoungCount}, DUAL_BREAK={skipDualBreakCount}, BLOCKED={skipBlockedCount}");
            }
        }

        protected override void OnBarUpdate()
        {
            if (BarsInProgress != 0)
                return;

            if (CurrentBar < BarsRequiredToTrade || CurrentBar < SwingStrength * 2 + 5)
                return;

            if (Bars.IsFirstBarOfSession)
                OnNewSession();

            DetectConfirmedSwing();
            RebuildTrendlines();
            ValidateTrendlines();

            DrawLines();
            UpdateKeyLevels();

            HandleRthOpeningGapInvalidation();
            ManageOpenPosition();

            if (Position.MarketPosition != MarketPosition.Flat)
            {
                LogBlockedBreaks("IN_POSITION");
                return;
            }

            string blockReason = TradeBlockReason();
            if (blockReason != null)
            {
                LogBlockedBreaks(blockReason);
                return;
            }

            // break detection & entry states
            if (pendingBreakDir == 0)
                DetectBreakSignal();

            if (pendingBreakDir != 0)
                TryEnterFromPendingBreak();
        }

        protected override void OnExecutionUpdate(Execution execution, string executionId, double price, int quantity,
            MarketPosition marketPosition, string orderId, DateTime time)
        {
            if (execution == null || execution.Order == null)
                return;

            // capture entry details
            if (execution.Order.OrderState == OrderState.Filled &&
                (execution.Order.Name == "BreakLong" || execution.Order.Name == "BreakShort"))
            {
                entryPrice = execution.Order.AverageFillPrice;
                activeEntrySignal = execution.Order.Name;

                breakevenMoved = false;

                // if risk wasn't set (edge case), compute fallback from max stop
                if (initialRiskTicks <= 0)
                    initialRiskTicks = HardStopMaxTicks;

                if (EnableLogs)
                    Log2($"[ENTRY] {Stamp()} {activeEntrySignal} qty={Position.Quantity} @ {entryPrice:0.00}, riskTicks={initialRiskTicks:0.0}, target={entryTargetPrice:0.00}");
            }
        }
        #endregion

        #region Core logic
        private void OnNewSession()
        {
            ResetSessionState();

            if (EnableLogs)
                Log2($"[SESSION] New session at {Time[0]}");
        }

        private void ResetSessionState()
        {
            rthGapCheckDone = false;

            activeEntrySignal = null;
            entryPrice = 0;
            entryTargetPrice = 0;
            initialRiskTicks = 0;
            breakevenMoved = false;
            currentHardStop = 0;

            uptrendLine = null;
            downtrendLine = null;
            pendingBreakDir = 0;
            pendingBreakBar = -1;
            pendingBreakAnchorBar = -1;
            pendingBreakAnchorPrice = 0;
            pendingBreakSlope = 0;
            pendingBreakLow = double.NaN;
            pendingBreakHigh = double.NaN;
            pendingBreakBBar = -1;
            pendingBreakStrong = false;
            pendingConfirmLow = double.NaN;
            pendingConfirmHigh = double.NaN;
            consumedLineKeys.Clear();
            loggedRejections.Clear();

            pivotHighs.Clear();
            pivotLows.Clear();
            uptrendSegments.Clear();
            downtrendSegments.Clear();
        }

        private void DetectConfirmedSwing()
        {
            int i = CurrentBar - SwingStrength;
            if (i < SwingStrength)
                return;

            double candidateHigh = AbsHigh(i);
            double candidateLow = AbsLow(i);
            bool isPivotHigh = true;
            bool isPivotLow = true;

            for (int j = i - SwingStrength; j <= i + SwingStrength; j++)
            {
                if (j < 0 || j > CurrentBar || j == i)
                    continue;

                if (AbsHigh(j) >= candidateHigh)
                    isPivotHigh = false;
                if (AbsLow(j) <= candidateLow)
                    isPivotLow = false;

                if (!isPivotHigh && !isPivotLow)
                    break;
            }

            if (isPivotHigh)
            {
                var sp = new SwingPoint(i, candidateHigh, AbsTime(i), true);
                if (AddSwing(pivotHighs, sp))
                    TryChainDowntrend(sp);
            }

            if (isPivotLow)
            {
                var sp = new SwingPoint(i, candidateLow, AbsTime(i), false);
                if (AddSwing(pivotLows, sp))
                    TryChainUptrend(sp);
            }
        }

        private bool AddSwing(List<SwingPoint> list, SwingPoint swing)
        {
            if (list.Count > 0)
            {
                SwingPoint last = list[list.Count - 1];
                if (Math.Abs((swing.Price - last.Price) / TickSize) < MinSwingDiffTicks)
                    return false;
                if (swing.BarIndex <= last.BarIndex)
                    return false;
            }

            list.Add(swing);
            while (list.Count > MaxSwingLookback)
                list.RemoveAt(0);
            return true;
        }

        private void RebuildTrendlines()
        {
            // Remove invalidated chained segments (body-cross rule).
            PruneInvalidSegments();

            // Primary tradable rays: latest valid chained segment if available, else fall back to scored search.
            TrendLineModel up = GetLatestValidSegment(uptrendSegments) ?? BuildUptrendLine();
            TrendLineModel dn = GetLatestValidSegment(downtrendSegments) ?? BuildDowntrendLine();

            uptrendLine = ChooseStableLine(uptrendLine, up);
            downtrendLine = ChooseStableLine(downtrendLine, dn);

            if (uptrendLine != null && consumedLineKeys.Contains(uptrendLine.Key))
                uptrendLine.IsConsumed = true;
            if (downtrendLine != null && consumedLineKeys.Contains(downtrendLine.Key))
                downtrendLine.IsConsumed = true;
        }

        private TrendLineModel ChooseStableLine(TrendLineModel current, TrendLineModel candidate)
        {
            if (candidate == null)
                return null;

            if (current == null)
                return candidate;

            // If current became invalid/consumed, allow replacement.
            if (!current.IsValid || current.IsConsumed)
                return candidate;

            // If the key is unchanged, keep current.
            if (current.Key == candidate.Key)
                return current;

            // v2b: no touch history to stabilise on. Pick the better-scoring line;
            // ties keep the current line.
            double curScore = ScoreTrendlineCandidate(current);
            double candScore = ScoreTrendlineCandidate(candidate);
            return candScore > curScore ? candidate : current;
        }

        private TrendLineModel BuildUptrendLine()
        {
            if (pivotLows.Count < 2)
                return null;

            TrendLineModel best = null;
            double bestScore = double.NegativeInfinity;

            for (int b = pivotLows.Count - 1; b >= 1; b--)
            {
                for (int a = b - 1; a >= 0; a--)
                {
                    SwingPoint A = pivotLows[a];
                    SwingPoint B = pivotLows[b];
                    if (B.Price <= A.Price)
                        continue;

                    TrendLineModel line = new TrendLineModel(true, A, B);
                    if (!IsSlopeValid(line))
                        continue;

                    // Validate through CurrentBar - 1 so a break candle on CurrentBar is not killed before DetectBreakSignal().
                    line.IsValid = ValidateZeroIntersection(line, A.BarIndex, CurrentBar - 1);
                    if (!line.IsValid)
                        continue;

                    double score = ScoreTrendlineCandidate(line);
                    if (score > bestScore)
                    {
                        bestScore = score;
                        best = line;
                    }
                }
            }

            return best;
        }

        private TrendLineModel BuildDowntrendLine()
        {
            if (pivotHighs.Count < 2)
                return null;

            TrendLineModel best = null;
            double bestScore = double.NegativeInfinity;

            for (int b = pivotHighs.Count - 1; b >= 1; b--)
            {
                for (int a = b - 1; a >= 0; a--)
                {
                    SwingPoint A = pivotHighs[a];
                    SwingPoint B = pivotHighs[b];
                    if (B.Price >= A.Price)
                        continue;

                    TrendLineModel line = new TrendLineModel(false, A, B);
                    if (!IsSlopeValid(line))
                        continue;

                    // Validate through CurrentBar - 1 so a break candle on CurrentBar is not killed before DetectBreakSignal().
                    line.IsValid = ValidateZeroIntersection(line, A.BarIndex, CurrentBar - 1);
                    if (!line.IsValid)
                        continue;

                    double score = ScoreTrendlineCandidate(line);
                    if (score > bestScore)
                    {
                        bestScore = score;
                        best = line;
                    }
                }
            }

            return best;
        }

        private double ScoreTrendlineCandidate(TrendLineModel line)
        {
            if (line == null)
                return double.NegativeInfinity;

            int span = Math.Max(0, line.B.BarIndex - line.A.BarIndex);
            int age = Math.Max(0, CurrentBar - line.A.BarIndex);

            // v2b: no touch history. Score prefers longer spans, then older
            // (more established) lines. This keeps v1's default
            // PreferDominantTrendline = true behaviour (+age).
            return span * 1000.0 + age;
        }

        private void TryChainDowntrend(SwingPoint newHigh)
        {
            // Need at least one prior confirmed pivot high.
            if (pivotHighs.Count < 2)
                return;

            SwingPoint prev = pivotHighs[pivotHighs.Count - 2];
            SwingPoint cur = newHigh;

            // Downtrend continuation requires lower high.
            if (cur.Price >= prev.Price)
                return;

            TrendLineModel seg = new TrendLineModel(false, prev, cur);
            if (!IsSlopeValid(seg))
                return;

            seg.IsValid = ValidateZeroIntersection(seg, prev.BarIndex, CurrentBar - 1);
            if (!seg.IsValid)
                return;

            if (downtrendSegments.Count == 0 || downtrendSegments[downtrendSegments.Count - 1].Key != seg.Key)
            {
                downtrendSegments.Add(seg);
                while (downtrendSegments.Count > MaxSwingLookback)
                    downtrendSegments.RemoveAt(0);
                if (EnableLogs)
                    Log2($"[CHAIN] DN seg {prev.BarIndex}->{cur.BarIndex} key={seg.Key}");
            }
        }

        private void TryChainUptrend(SwingPoint newLow)
        {
            if (pivotLows.Count < 2)
                return;

            SwingPoint prev = pivotLows[pivotLows.Count - 2];
            SwingPoint cur = newLow;

            // Uptrend continuation requires higher low.
            if (cur.Price <= prev.Price)
                return;

            TrendLineModel seg = new TrendLineModel(true, prev, cur);
            if (!IsSlopeValid(seg))
                return;

            seg.IsValid = ValidateZeroIntersection(seg, prev.BarIndex, CurrentBar - 1);
            if (!seg.IsValid)
                return;

            if (uptrendSegments.Count == 0 || uptrendSegments[uptrendSegments.Count - 1].Key != seg.Key)
            {
                uptrendSegments.Add(seg);
                while (uptrendSegments.Count > MaxSwingLookback)
                    uptrendSegments.RemoveAt(0);
                if (EnableLogs)
                    Log2($"[CHAIN] UP seg {prev.BarIndex}->{cur.BarIndex} key={seg.Key}");
            }
        }

        private void PruneInvalidSegments()
        {
            // Remove any segment invalidated by body-cross on the prior bar (CurrentBar - 1),
            // leaving CurrentBar intact so DetectBreakSignal() can evaluate breaks on this bar.
            int prevBar = CurrentBar - 1;
            if (prevBar < 0)
                return;
            if (uptrendSegments.Count > 0)
                uptrendSegments.RemoveAll(l => l == null || !ValidateZeroIntersection(l, prevBar, prevBar));
            if (downtrendSegments.Count > 0)
                downtrendSegments.RemoveAll(l => l == null || !ValidateZeroIntersection(l, prevBar, prevBar));
        }

        private TrendLineModel GetLatestValidSegment(List<TrendLineModel> segments)
        {
            if (segments == null || segments.Count == 0)
                return null;
            for (int i = segments.Count - 1; i >= 0; i--)
            {
                TrendLineModel s = segments[i];
                if (s != null && s.IsValid && !s.IsConsumed)
                    return s;
            }
            return null;
        }

        private TrendLineModel GetParentSegment(List<TrendLineModel> segments, TrendLineModel latest)
        {
            if (segments == null || latest == null)
                return null;
            for (int i = segments.Count - 1; i >= 0; i--)
            {
                TrendLineModel s = segments[i];
                if (s == null || !s.IsValid || s.IsConsumed)
                    continue;
                // continuity parent: parent.B == latest.A
                if (s.B.BarIndex == latest.A.BarIndex)
                    return s;
            }
            return null;
        }

        private bool IsSlopeValid(TrendLineModel line)
        {
            double slopeTicksPerBar = line.Slope / TickSize;
            if (line.IsUptrend && slopeTicksPerBar <= 0)
                return false;
            if (!line.IsUptrend && slopeTicksPerBar >= 0)
                return false;
            if (Math.Abs(slopeTicksPerBar) < 0.01)
                return false;
            return true;
        }

        private void ValidateTrendlines()
        {
            int endBar = Math.Max(0, CurrentBar - 1);
            if (uptrendLine != null)
                uptrendLine.IsValid = IsSlopeValid(uptrendLine) && ValidateZeroIntersection(uptrendLine, uptrendLine.A.BarIndex, endBar);
            if (downtrendLine != null)
                downtrendLine.IsValid = IsSlopeValid(downtrendLine) && ValidateZeroIntersection(downtrendLine, downtrendLine.A.BarIndex, endBar);
        }

        // Invalidation rule (Tori-style): a line is invalid if it crosses the candle BODY.
        // Applies to any line we draw (up or down). Strict/inclusive: touching body edge counts as invalid.
        private bool ValidateZeroIntersection(TrendLineModel line, int fromBar, int toBar)
        {
            if (line == null)
                return false;

            int start = Math.Max(0, fromBar);
            int end = Math.Min(CurrentBar, toBar);
            for (int b = start; b <= end; b++)
            {
                double lv = line.ValueAtBar(b);
                double o = AbsOpen(b);
                double c = AbsClose(b);
                double bodyLow = Math.Min(o, c);
                double bodyHigh = Math.Max(o, c);

                if (lv >= bodyLow && lv <= bodyHigh)
                    return false;
            }
            return true;
        }

        private void DetectBreakSignal()
        {
            string longReason = BreakRejectionReason(downtrendLine, +1);
            string shortReason = BreakRejectionReason(uptrendLine, -1);
            bool longBreak = longReason == null;
            bool shortBreak = shortReason == null;

            // avoid ambiguous dual-break bars
            if (longBreak && shortBreak)
            {
                if (LogRejectionOnce(downtrendLine.Key + "|" + uptrendLine.Key + "|DUAL_BREAK",
                        $"[SKIP] {Stamp()} dual-break bar, both lines broken, no trade, close={Close[0]:0.00}"))
                    skipDualBreakCount++;
                return;
            }

            if (longBreak)
                ArmPendingBreak(+1, downtrendLine);
            else
                LogLineRejection(downtrendLine, +1, longReason);

            if (shortBreak)
                ArmPendingBreak(-1, uptrendLine);
            else
                LogLineRejection(uptrendLine, -1, shortReason);
        }

        private void ArmPendingBreak(int dir, TrendLineModel line)
        {
            pendingBreakDir = dir;
            pendingBreakBar = CurrentBar;
            pendingBreakAnchorBar = line.A.BarIndex;
            pendingBreakAnchorPrice = line.A.Price;
            pendingBreakSlope = line.Slope;
            pendingBreakLow = Low[0];
            pendingBreakHigh = High[0];
            pendingBreakBBar = line.B.BarIndex;
            pendingConfirmLow = double.NaN;
            pendingConfirmHigh = double.NaN;

            // Strong-break: the break candle closes at least StrongBreakPoints
            // beyond the line (close minus line value for longs, line value minus
            // close for shorts). It counts as its own confirmation.
            double lv = line.ValueAtBar(CurrentBar);
            double beyond = dir > 0 ? Close[0] - lv : lv - Close[0];
            pendingBreakStrong = beyond >= StrongBreakPoints;

            consumedLineKeys.Add(line.Key);
            line.IsConsumed = true;

            if (EnableLogs)
                Log2($"[BREAK] {Stamp()} {(dir > 0 ? "LONG" : "SHORT")} break, close={Close[0]:0.00}, line={line.Key}, strong={pendingBreakStrong}, beyond={beyond:0.00}pts");
        }

        // Null when this bar is a valid break of the line. Otherwise why not:
        // NO_LINE / NO_BREAK (no visible break to explain), or LINE_INVALID /
        // LINE_CONSUMED / LINE_TOO_YOUNG (price closed beyond the line but a
        // gate rejected it; these are the ones worth logging).
        private string BreakRejectionReason(TrendLineModel line, int dir)
        {
            if (line == null)
                return "NO_LINE";

            double lv = line.ValueAtBar(CurrentBar);
            bool beyond = dir > 0 ? Close[0] > lv : Close[0] < lv;
            if (!beyond)
                return "NO_BREAK";

            if (!line.IsValid)
                return "LINE_INVALID";
            if (line.IsConsumed)
                return "LINE_CONSUMED";
            // v2b: ZERO touches. A line is tradable once MinBarsFromFirstTouch
            // bars have passed since anchor B printed (re-keyed from FirstTouchBar).
            if (CurrentBar - line.B.BarIndex < MinBarsFromFirstTouch)
                return "LINE_TOO_YOUNG";

            return null;
        }

        private void LogLineRejection(TrendLineModel line, int dir, string reason)
        {
            if (reason == null || reason == "NO_LINE" || reason == "NO_BREAK")
                return;

            string msg = $"[SKIP] {Stamp()} {(dir > 0 ? "LONG" : "SHORT")} break rejected: {reason}, close={Close[0]:0.00}, line={line.Key}";
            if (!LogRejectionOnce(line.Key + "|" + reason, msg))
                return;

            if (reason == "LINE_INVALID")
                skipLineInvalidCount++;
            else if (reason == "LINE_CONSUMED")
                skipLineConsumedCount++;
            else if (reason == "LINE_TOO_YOUNG")
                skipLineTooYoungCount++;
        }

        // Break detection is gated off (in a position, outside the entry
        // window, opening warmup). If a valid break is printing anyway, log
        // once per line why it cannot be taken.
        private void LogBlockedBreaks(string blockReason)
        {
            if (pendingBreakDir != 0)
                return;

            LogBlockedBreak(downtrendLine, +1, blockReason);
            LogBlockedBreak(uptrendLine, -1, blockReason);
        }

        private void LogBlockedBreak(TrendLineModel line, int dir, string blockReason)
        {
            if (BreakRejectionReason(line, dir) != null)
                return;

            string msg = $"[SKIP] {Stamp()} {(dir > 0 ? "LONG" : "SHORT")} break blocked: {blockReason}, close={Close[0]:0.00}, line={line.Key}";
            if (LogRejectionOnce(line.Key + "|BLOCKED_" + blockReason, msg))
                skipBlockedCount++;
        }

        private void TryEnterFromPendingBreak()
        {
            if (pendingBreakDir == 0)
                return;

            // Strong break: the break candle is its own confirmation. Enter on the
            // break bar itself (order at this bar's close, fills at the next open).
            if (pendingBreakStrong && CurrentBar == pendingBreakBar)
            {
                pendingConfirmLow = double.NaN;
                pendingConfirmHigh = double.NaN;
                TryEnterBreakNow("StrongBreak");
                return;
            }

            // Normal path: the bar after the break bar is the confirmation candle.
            // It must OPEN and CLOSE beyond the line. A wick crossing the line does
            // not invalidate it. If it fails, the pending break is cancelled.
            if (CurrentBar == pendingBreakBar + 1)
            {
                double lv = PendingBreakLineValueAt(CurrentBar);
                bool openBeyond = pendingBreakDir > 0 ? Open[0] > lv : Open[0] < lv;
                bool closeBeyond = pendingBreakDir > 0 ? Close[0] > lv : Close[0] < lv;

                if (openBeyond && closeBeyond)
                {
                    pendingConfirmLow = Low[0];
                    pendingConfirmHigh = High[0];
                    TryEnterBreakNow("Confirmation");
                }
                else
                {
                    skipConfirmFailCount++;
                    if (EnableLogs)
                        Log2($"[PENDING] {Stamp()} confirmation candle failed (open/close not beyond line), cancelling break, close={Close[0]:0.00}");
                    ClearPendingBreak();
                }
                return;
            }

            // Safety net: pending break older than the confirmation bar without resolution.
            if (CurrentBar > pendingBreakBar + 1)
            {
                if (EnableLogs)
                    Log2($"[PENDING] {Stamp()} stale pending break, cancelling");
                ClearPendingBreak();
            }
        }

        private void TryEnterBreakNow(string mode)
        {
            if (!EvaluateBreakEntry(pendingBreakDir, out double stopPx, out double targetPx, out double riskTicks, out string failReason))
            {
                if (failReason == "KEY_LEVEL_BLOCK")
                    skipKeyLevelBlockCount++;
                else if (failReason == "MAX_STOP_EXCEEDED")
                    skipMaxStopExceededCount++;
                else
                    skipOtherCount++;

                if (EnableLogs)
                    Log2($"[SKIP] {Stamp()} Break {mode} failed: {failReason}, close={Close[0]:0.00}");
                ClearPendingBreak();
                return;
            }

            initialRiskTicks = riskTicks;
            entryTargetPrice = targetPx;

            string signal = pendingBreakDir > 0 ? "BreakLong" : "BreakShort";
            if (pendingBreakDir > 0)
                EnterLong(DefaultQuantity, "BreakLong");
            else
                EnterShort(DefaultQuantity, "BreakShort");

            // Hard stop (break-candle stop). Profit target 2R or Key-level capped.
            // [NT8-VERIFY] SetProfitTarget called once at entry is assumed to leave
            // a working limit order for the life of the position, same as v1's
            // SetStopLoss pattern. Confirm in NT8 that the target order stays live.
            currentHardStop = stopPx;
            SetStopForSignal(signal, currentHardStop);
            SetProfitTargetForSignal(signal, targetPx);

            if (EnableLogs)
                Log2($"[ENTRY-ARMED] Break {mode} dir={(pendingBreakDir > 0 ? "LONG" : "SHORT")}, riskTicks={riskTicks:0.0} ({riskTicks * TickSize:0.00}pts), stop={stopPx:0.00}, target={targetPx:0.00}");

            ClearPendingBreak();
        }

        // Entry evaluation for a pending break. Entry is estimated as the current
        // close (same approximation as v1's risk gate). No risk gates in v2b:
        // no RR gate, no dollar-risk cap, no max trades, no cooldown, no news
        // blackout, no daily loss limit, no volatility filter.
        private bool EvaluateBreakEntry(int dir, out double stopPx, out double targetPx, out double riskTicks, out string failReason)
        {
            stopPx = 0;
            targetPx = 0;
            riskTicks = 0;
            failReason = "UNKNOWN";

            double entry = Close[0];

            // --- Stop selection ---
            // Candidate 1: break-candle extreme +/- HardStopBufferTicks (1 tick).
            double breakStop = dir > 0
                ? pendingBreakLow - HardStopBufferTicks * TickSize
                : pendingBreakHigh + HardStopBufferTicks * TickSize;
            double risk1Ticks = dir > 0 ? (entry - breakStop) / TickSize : (breakStop - entry) / TickSize;

            double chosenStop = double.NaN;
            double chosenRiskTicks = 0;

            if (risk1Ticks > 0 && risk1Ticks <= HardStopMaxTicks)
            {
                chosenStop = breakStop;
                chosenRiskTicks = risk1Ticks;
            }
            else
            {
                // Candidate 2: confirmation-candle extreme. Only exists on the
                // confirmation path; a strong break has no confirmation candle.
                bool hasConf = !double.IsNaN(pendingConfirmLow) && !double.IsNaN(pendingConfirmHigh);
                if (hasConf)
                {
                    double confStop = dir > 0
                        ? pendingConfirmLow - HardStopBufferTicks * TickSize
                        : pendingConfirmHigh + HardStopBufferTicks * TickSize;
                    double risk2Ticks = dir > 0 ? (entry - confStop) / TickSize : (confStop - entry) / TickSize;
                    if (risk2Ticks > 0 && risk2Ticks <= HardStopMaxTicks)
                    {
                        chosenStop = confStop;
                        chosenRiskTicks = risk2Ticks;
                    }
                    else
                    {
                        // Both candidate stops are beyond MaxStopLoss: no trade.
                        failReason = "MAX_STOP_EXCEEDED";
                        return false;
                    }
                }
                else
                {
                    // Strong-break path: no confirmation candle to fall back to.
                    failReason = risk1Ticks <= 0 ? "NON_POSITIVE_RISK" : "MAX_STOP_EXCEEDED";
                    return false;
                }
            }

            // --- Key levels filter (block within 1R, cap target at 1-2R) ---
            double riskPoints = chosenRiskTicks * TickSize;
            if (!ApplyKeyLevelFilter(dir, entry, riskPoints, pendingBreakBBar, out double target, out string klFail))
            {
                failReason = klFail;
                return false;
            }

            stopPx = chosenStop;
            targetPx = target;
            riskTicks = chosenRiskTicks;
            failReason = "OK";
            return true;
        }

        // Key levels filter (fresh spec section 6). Measured in the trade
        // direction, from the estimated entry to the nearest Key level:
        //   nearest level < 1R away  -> block the trade
        //   nearest level in [1R, 2R) -> cap the target at that level
        //   nearest level >= 2R away  -> target stays 2R
        // Boundary choice (spec is silent at exactly 1R): a level exactly at 1R
        // caps rather than blocks, since the spec says a 1R target is acceptable.
        // The broken line's own Anchor 2 is excluded from the filter (Dec 8 call).
        private bool ApplyKeyLevelFilter(int dir, double entry, double riskPoints, int anchor2Bar, out double targetPrice, out string failReason)
        {
            targetPrice = entry + dir * 2.0 * riskPoints;
            failReason = "OK";

            List<double> levels = new List<double>();

            if (!double.IsNaN(premarketHigh)) levels.Add(premarketHigh);
            if (!double.IsNaN(premarketLow)) levels.Add(premarketLow);
            if (!double.IsNaN(yesterdayHigh)) levels.Add(yesterdayHigh);
            if (!double.IsNaN(yesterdayLow)) levels.Add(yesterdayLow);
            if (!double.IsNaN(priorDayHigh)) levels.Add(priorDayHigh);
            if (!double.IsNaN(priorDayLow)) levels.Add(priorDayLow);
            if (!double.IsNaN(dailyVwapValue)) levels.Add(dailyVwapValue);
            if (!double.IsNaN(weeklyVwapValue)) levels.Add(weeklyVwapValue);

            double gann = NearestGannLevelInDirection(entry, dir);
            if (!double.IsNaN(gann)) levels.Add(gann);

            if (UseSwingHighLowLevels)
            {
                foreach (SwingPoint sp in pivotHighs)
                {
                    if (sp.BarIndex == anchor2Bar) continue; // exclude the broken line's own Anchor 2
                    levels.Add(sp.Price);
                }
                foreach (SwingPoint sp in pivotLows)
                {
                    if (sp.BarIndex == anchor2Bar) continue; // exclude the broken line's own Anchor 2
                    levels.Add(sp.Price);
                }
            }

            double nearestDist = double.PositiveInfinity;
            double nearestLevel = double.NaN;
            foreach (double lv in levels)
            {
                double dist = dir > 0 ? lv - entry : entry - lv;
                if (dist <= 0) continue; // only levels ahead in the trade direction
                if (dist < nearestDist)
                {
                    nearestDist = dist;
                    nearestLevel = lv;
                }
            }

            if (double.IsNaN(nearestLevel))
                return true; // no level ahead: 2R target stands

            if (nearestDist < riskPoints)
            {
                failReason = "KEY_LEVEL_BLOCK";
                if (EnableLogs)
                    Log2($"[KEYLVL] BLOCK level={nearestLevel:0.00} dist={nearestDist:0.00}pts < 1R={riskPoints:0.00}pts");
                return false;
            }

            if (nearestDist < 2.0 * riskPoints)
            {
                targetPrice = nearestLevel; // cap the target at the level
                if (EnableLogs)
                    Log2($"[KEYLVL] CAP target at level={nearestLevel:0.00} dist={nearestDist:0.00}pts (1R={riskPoints:0.00}pts)");
            }

            return true;
        }

        // Nearest Gann Square-of-Nine level strictly in the trade direction.
        // Returns NaN when no Gann level exists in that direction.
        private double NearestGannLevelInDirection(double entry, int dir)
        {
            int idx = Array.BinarySearch(GannLevels, entry);
            if (dir > 0)
            {
                int above = idx >= 0 ? idx + 1 : ~idx;
                if (above >= GannLevels.Length) return double.NaN;
                return GannLevels[above];
            }
            else
            {
                int below = idx >= 0 ? idx - 1 : ~idx - 1;
                if (below < 0) return double.NaN;
                return GannLevels[below];
            }
        }

        private void ManageOpenPosition()
        {
            if (Position.MarketPosition == MarketPosition.Flat)
                return;

            int dir = Position.MarketPosition == MarketPosition.Long ? +1 : -1;
            double close = Close[0];
            double unrealizedTicks = dir > 0 ? (close - entryPrice) / TickSize : (entryPrice - close) / TickSize;

            // Breakeven at 1R: move the hard stop to entry +/- buffer.
            // v2b exits are stop or target only; there is no safety-line exit,
            // no safety-line trail, no partial exit and no parent-line take profit.
            if (!breakevenMoved && initialRiskTicks > 0 && unrealizedTicks >= initialRiskTicks)
            {
                double beStop = dir > 0
                    ? entryPrice + BreakevenBufferTicks * TickSize
                    : entryPrice - BreakevenBufferTicks * TickSize;

                if ((dir > 0 && beStop > currentHardStop) || (dir < 0 && beStop < currentHardStop) || currentHardStop == 0)
                {
                    currentHardStop = beStop;
                    SetStopForSignal(activeEntrySignal, currentHardStop);
                }

                breakevenMoved = true;
                if (EnableLogs)
                    Log2($"[RISK] Move to BE stop={currentHardStop:0.00}");
            }

            // Session close flatten. In extended-hours mode the flatten is at the
            // 16:00 ETH close, not SessionClose (15:00), so no position is open
            // across the 17:00 session reset that wipes trade state.
            int closeTime = AllowExtendedHours ? 160000 : SessionClose;
            if (ToTime(Time[0]) >= closeTime)
            {
                if (dir > 0) ExitLong("SessionClose", activeEntrySignal);
                else ExitShort("SessionClose", activeEntrySignal);
            }
        }
        #endregion

        #region Key levels
        private void UpdateKeyLevels()
        {
            // --- Daily / Weekly VWAP (ported from ESCombinedVWAPSimWideNonA) ---
            if (Bars.IsFirstBarOfSession)
            {
                dailyCumPV = 0.0;
                dailyCumV = 0.0;
                dailyVwapValue = double.NaN;

                // Only a true Sunday session open seeds the weekly. A partial
                // week (history starting mid-week) is never traded as W.
                if (Time[0].DayOfWeek == DayOfWeek.Sunday)
                {
                    weeklyCumPV = 0.0;
                    weeklyCumV = 0.0;
                    weeklySeeded = true;
                }
            }

            double typicalPrice = (Open[0] + High[0] + Low[0] + Close[0]) / 4.0;
            dailyCumPV += typicalPrice * Volume[0];
            dailyCumV += Volume[0];
            dailyVwapValue = dailyCumV > 0.0 ? dailyCumPV / dailyCumV : double.NaN;

            if (weeklySeeded)
            {
                weeklyCumPV += typicalPrice * Volume[0];
                weeklyCumV += Volume[0];
                weeklyVwapValue = weeklyCumV > 0.0 ? weeklyCumPV / weeklyCumV : double.NaN;
            }

            // --- Pre-market / day / yesterday high-low on a 03:00-03:00 CT day clock ---
            // The spec's session starts at 03:00 CT. Bars from 00:00-03:00 belong
            // to the previous day's 03:00-03:00 session. Day high/low therefore
            // run 03:00-03:00, not the NT8 session (17:00-16:00).
            DateTime dayKey = Time[0].TimeOfDay >= new TimeSpan(3, 0, 0) ? Time[0].Date : Time[0].Date.AddDays(-1);
            if (currentKeyDay == DateTime.MinValue || dayKey != currentKeyDay)
            {
                if (currentKeyDay != DateTime.MinValue && !double.IsNaN(dayHigh) && !double.IsNaN(dayLow))
                {
                    yesterdayHigh = dayHigh;
                    yesterdayLow = dayLow;
                }
                currentKeyDay = dayKey;
                dayHigh = double.NaN;
                dayLow = double.NaN;
                priorDayHigh = double.NaN;
                priorDayLow = double.NaN;
                premarketHigh = double.NaN;
                premarketLow = double.NaN;
            }

            // Snapshot developing day high/low entering this bar so a breakout bar's
            // own wick does not self-block in ApplyKeyLevelFilter().
            priorDayHigh = dayHigh;
            priorDayLow = dayLow;

            dayHigh = double.IsNaN(dayHigh) ? High[0] : Math.Max(dayHigh, High[0]);
            dayLow = double.IsNaN(dayLow) ? Low[0] : Math.Min(dayLow, Low[0]);

            TimeSpan tod = Time[0].TimeOfDay;
            if (tod >= new TimeSpan(3, 0, 0) && tod < new TimeSpan(8, 30, 0))
            {
                premarketHigh = double.IsNaN(premarketHigh) ? High[0] : Math.Max(premarketHigh, High[0]);
                premarketLow = double.IsNaN(premarketLow) ? Low[0] : Math.Min(premarketLow, Low[0]);
            }
        }
        #endregion

        #region Filters/helpers
        // Log helper. Some NT8 builds do not expose OutputTab2 routing APIs.
        // We keep a single logging path that always compiles: Print() with a strategy prefix.
        private void Log2(string msg)
        {
            // Prefix so Output window filtering is easy even when multiple strategies are running.
            Print($"[ESTrendline_v2b] {msg}");
        }

        private string Stamp()
        {
            return Time[0].ToString("yyyy-MM-dd HH:mm");
        }

        // Prints a rejection line at most once per key (one line, one reason),
        // so a level price sits beyond for many bars logs a single line.
        // Returns true when the rejection is newly recorded.
        private bool LogRejectionOnce(string key, string msg)
        {
            if (!loggedRejections.Add(key))
                return false;
            if (EnableLogs)
                Log2(msg);
            return true;
        }

        private void HandleRthOpeningGapInvalidation()
        {
            if (rthGapCheckDone)
                return;

            int t = ToTime(Time[0]);
            if (t < SessionStart)
                return;

            // Only run on/near the RTH open. If the strategy is enabled mid-day, do NOT gap-invalidate lines.
            if (!IsInFirstMinutesFromSessionStart(Time[0], 5))
                return;

            // Run once when we first enter RTH window.
            rthGapCheckDone = true;
            double openPx = Open[0];

            if (uptrendLine != null && uptrendLine.IsValid)
            {
                double upVal = uptrendLine.ValueAtBar(CurrentBar);
                if (openPx < upVal)
                {
                    uptrendLine.IsValid = false;
                    uptrendLine.IsConsumed = true;
                    consumedLineKeys.Add(uptrendLine.Key);
                    if (EnableLogs)
                        Log2($"[GAP] RTH open gapped below uptrend line. Invalidating {uptrendLine.Key}");
                }
            }

            if (downtrendLine != null && downtrendLine.IsValid)
            {
                double dnVal = downtrendLine.ValueAtBar(CurrentBar);
                if (openPx > dnVal)
                {
                    downtrendLine.IsValid = false;
                    downtrendLine.IsConsumed = true;
                    consumedLineKeys.Add(downtrendLine.Key);
                    if (EnableLogs)
                        Log2($"[GAP] RTH open gapped above downtrend line. Invalidating {downtrendLine.Key}");
                }
            }
        }

        // Null when a new trade may open; otherwise the blocking reason.
        // Logging only: any non-null reason blocks trading exactly as the
        // old CanOpenNewTrade() == false did.
        private string TradeBlockReason()
        {
            int t = ToTime(Time[0]);
            // RTH entry window. Skipped when AllowExtendedHours is on so the
            // strategy can take trades after hours on an ETH chart. The 5-minute
            // warmup below still applies (anchored to SessionStart, 08:30).
            if (!AllowExtendedHours && (t < SessionStart || t > SessionEndNoNewEntries))
                return "OUTSIDE_ENTRY_WINDOW";

            if (Position.MarketPosition != MarketPosition.Flat)
                return "IN_POSITION";

            // first 5 minutes open warmup
            if (IsInFirstMinutesFromSessionStart(Time[0], 5))
                return "OPENING_WARMUP";

            return null;
        }

        private bool IsInFirstMinutesFromSessionStart(DateTime barTime, int minutes)
        {
            TimeSpan start = SessionIntToTimeSpan(SessionStart);
            TimeSpan tod = barTime.TimeOfDay;
            // Inclusive upper bound so the first 5-min RTH bar (timestamped 08:35:00) is matched.
            return tod >= start && tod <= start.Add(TimeSpan.FromMinutes(minutes));
        }

        private TimeSpan SessionIntToTimeSpan(int hhmmss)
        {
            int h = hhmmss / 10000;
            int m = (hhmmss % 10000) / 100;
            int s = hhmmss % 100;
            h = Math.Max(0, Math.Min(23, h));
            m = Math.Max(0, Math.Min(59, m));
            s = Math.Max(0, Math.Min(59, s));
            return new TimeSpan(h, m, s);
        }

        private double PendingBreakLineValueAt(int absBar)
        {
            if (pendingBreakAnchorBar < 0)
                return double.NaN;
            return pendingBreakAnchorPrice + pendingBreakSlope * (absBar - pendingBreakAnchorBar);
        }

        private void ClearPendingBreak()
        {
            pendingBreakDir = 0;
            pendingBreakBar = -1;
            pendingBreakAnchorBar = -1;
            pendingBreakAnchorPrice = 0;
            pendingBreakSlope = 0;
            pendingBreakLow = double.NaN;
            pendingBreakHigh = double.NaN;
            pendingBreakBBar = -1;
            pendingBreakStrong = false;
            pendingConfirmLow = double.NaN;
            pendingConfirmHigh = double.NaN;
        }

        private void SetStopForSignal(string signal, double stopPrice)
        {
            // stop is updated per signal; managed approach
            SetStopLoss(signal, CalculationMode.Price, stopPrice, false);
        }

        private void SetProfitTargetForSignal(string signal, double targetPrice)
        {
            // target is fixed at entry; managed approach, same pattern as the stop
            SetProfitTarget(signal, CalculationMode.Price, targetPrice);
        }
        #endregion

        #region Absolute-index accessors
        private int ToRel(int absBar)
        {
            return CurrentBar - absBar;
        }

        private double AbsHigh(int absBar)
        {
            int rel = ToRel(absBar);
            if (rel < 0 || rel > CurrentBar) return double.NaN;
            return High[rel];
        }

        private double AbsLow(int absBar)
        {
            int rel = ToRel(absBar);
            if (rel < 0 || rel > CurrentBar) return double.NaN;
            return Low[rel];
        }

        private double AbsOpen(int absBar)
        {
            int rel = ToRel(absBar);
            if (rel < 0 || rel > CurrentBar) return double.NaN;
            return Open[rel];
        }

        private double AbsClose(int absBar)
        {
            int rel = ToRel(absBar);
            if (rel < 0 || rel > CurrentBar) return double.NaN;
            return Close[rel];
        }

        private DateTime AbsTime(int absBar)
        {
            int rel = ToRel(absBar);
            if (rel < 0 || rel > CurrentBar) return Core.Globals.MinDate;
            return Time[rel];
        }
        #endregion

        #region Drawing
        private void DrawLines()
        {
            if (!ShowLinesOnChart)
                return;

            if (uptrendLine != null)
            {
                // Draw as a ray: anchor at A and extend to current bar using projected value.
                double yNow = uptrendLine.ValueAtBar(CurrentBar);
                Draw.Line(this, TagUp, false,
                    CurrentBar - uptrendLine.A.BarIndex, uptrendLine.A.Price,
                    0, yNow,
                    Brushes.LimeGreen, DashStyleHelper.Solid, 2);
            }

            if (downtrendLine != null)
            {
                double yNow = downtrendLine.ValueAtBar(CurrentBar);
                Draw.Line(this, TagDn, false,
                    CurrentBar - downtrendLine.A.BarIndex, downtrendLine.A.Price,
                    0, yNow,
                    Brushes.OrangeRed, DashStyleHelper.Solid, 2);
            }

            if (ShowContinuationLines)
            {
                TrendLineModel upCont = GetLatestValidSegment(uptrendSegments);
                TrendLineModel dnCont = GetLatestValidSegment(downtrendSegments);
                TrendLineModel upParent = GetParentSegment(uptrendSegments, upCont);
                TrendLineModel dnParent = GetParentSegment(downtrendSegments, dnCont);

                if (upParent != null)
                {
                    double yNow = upParent.ValueAtBar(CurrentBar);
                    Draw.Line(this, TagUpParent, false,
                        CurrentBar - upParent.A.BarIndex, upParent.A.Price,
                        0, yNow,
                        Brushes.LightGreen, DashStyleHelper.Dash, 1);
                }
                if (upCont != null)
                {
                    double yNow = upCont.ValueAtBar(CurrentBar);
                    Draw.Line(this, TagUpCont, false,
                        CurrentBar - upCont.A.BarIndex, upCont.A.Price,
                        0, yNow,
                        Brushes.LimeGreen, DashStyleHelper.Solid, 2);
                }

                if (dnParent != null)
                {
                    double yNow = dnParent.ValueAtBar(CurrentBar);
                    Draw.Line(this, TagDnParent, false,
                        CurrentBar - dnParent.A.BarIndex, dnParent.A.Price,
                        0, yNow,
                        Brushes.Orange, DashStyleHelper.Dash, 1);
                }
                if (dnCont != null)
                {
                    double yNow = dnCont.ValueAtBar(CurrentBar);
                    Draw.Line(this, TagDnCont, false,
                        CurrentBar - dnCont.A.BarIndex, dnCont.A.Price,
                        0, yNow,
                        Brushes.DeepSkyBlue, DashStyleHelper.Solid, 2);
                }
            }
            else
            {
                RemoveDrawObject(TagUpParent);
                RemoveDrawObject(TagUpCont);
                RemoveDrawObject(TagDnParent);
                RemoveDrawObject(TagDnCont);
            }
        }
        #endregion
    }
}
