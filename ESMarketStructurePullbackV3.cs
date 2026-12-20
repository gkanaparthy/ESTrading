// ---- Using / namespace ----
using System;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.IO;
using System.Windows.Media;
using NinjaTrader.Cbi;
using NinjaTrader.Data;
using NinjaTrader.NinjaScript;
using NinjaTrader.NinjaScript.Indicators;
using NinjaTrader.NinjaScript.DrawingTools;

namespace NinjaTrader.NinjaScript.Strategies
{
	public class ESMarketStructurePullbackV3 : Strategy
	{
		// ---- Parameters ----
		[NinjaScriptProperty]
		public bool S1First21
		{ get; set; }

		[NinjaScriptProperty]
		public bool S2Momentum10
		{ get; set; }

		[NinjaScriptProperty]
		public bool S3Reclaim21
		{ get; set; }

		[NinjaScriptProperty]
		public bool S4VWAP50
		{ get; set; }

		[NinjaScriptProperty]
		public bool S5Recovery
		{ get; set; }

		[NinjaScriptProperty]
		public bool S6Compression
		{ get; set; }

		[NinjaScriptProperty]
		public bool S7Exhaustion
		{ get; set; }

		[NinjaScriptProperty]
		public bool S8MeanReversion
		{ get; set; }

		[NinjaScriptProperty]
		public bool Longs
		{ get; set; }

		[NinjaScriptProperty]
		public bool Shorts
		{ get; set; }

		[NinjaScriptProperty]
		public bool ForwardOnly
		{ get; set; }

		[NinjaScriptProperty]
		public bool Annotate
		{ get; set; }

		[NinjaScriptProperty, Range(0, 235959)]
		public int StartHHmmss
		{ get; set; }

		[NinjaScriptProperty, Range(0, 235959)]
		public int EndHHmmss
		{ get; set; }

		[NinjaScriptProperty, Range(1, 20)]
		public int ExpiryBars
		{ get; set; }

		[NinjaScriptProperty, Range(1, 100)]
		public int MaxLosses
		{ get; set; }

		[NinjaScriptProperty, Range(1, 100)]
		public int TradeSize
		{ get; set; }

		[NinjaScriptProperty, Range(1, 100)]
		public int TargetQty
		{ get; set; }

		[NinjaScriptProperty, Range(0.1, 20.0)]
		public double TargetR
		{ get; set; }

		[NinjaScriptProperty]
		public bool Runner
		{ get; set; }

		[NinjaScriptProperty]
		public bool BreakEven
		{ get; set; }

		[NinjaScriptProperty]
		public bool Use200
		{ get; set; }

		[NinjaScriptProperty]
		public bool UseVWAP
		{ get; set; }

		[NinjaScriptProperty]
		public bool Csv
		{ get; set; }

		[NinjaScriptProperty, Range(0.0, 1000000.0)]
		public double RiskCap
		{ get; set; }

		[NinjaScriptProperty, Range(1, 100)]
		public int MaxTrades
		{ get; set; }

		[NinjaScriptProperty, Range(1.0, 1000000.0)]
		public double DailyLoss
		{ get; set; }

		[NinjaScriptProperty]
		public bool ScanAllSetups
		{ get; set; }

		[NinjaScriptProperty]
		public bool ShowDashboard
		{ get; set; }

		[NinjaScriptProperty]
		public bool ShowNearMisses
		{ get; set; }

		[NinjaScriptProperty]
		public bool RequireImpulse
		{ get; set; }

		// Opt-in S1 experiment: refresh on fresh extremes and anchor risk to the rejection bar.
		[NinjaScriptProperty]
		public bool UseMovingImpulse
		{ get; set; }

		[NinjaScriptProperty]
		public bool RequireFirstPullback
		{ get; set; }

		[NinjaScriptProperty, Range(1, 100)]
		public int ImpulseLookback
		{ get; set; }

		[NinjaScriptProperty, Range(1, 100)]
		public int ImpulseBreakoutLookback
		{ get; set; }

		[NinjaScriptProperty, Range(0.0, 20.0)]
		public double ImpulseATRMultiplier
		{ get; set; }

		[NinjaScriptProperty, Range(0, 100)]
		public int TouchToleranceTicks
		{ get; set; }

		[NinjaScriptProperty, Range(0.0, 1.0)]
		public double MinCloseLocation
		{ get; set; }

		[NinjaScriptProperty, Range(0.0, 20.0)]
		public double MinRiskATR
		{ get; set; }

		[NinjaScriptProperty, Range(0.0, 20.0)]
		public double MaxRiskATR
		{ get; set; }

		[NinjaScriptProperty, Range(1, 100)]
		public int SlopeLookback
		{ get; set; }

		[NinjaScriptProperty]
		[Display(Name = "EnableS9", GroupName = "S9 Trend Continuation", Order = 0)]
		public bool EnableS9 { get; set; }

		[NinjaScriptProperty]
		[Display(Name = "S9EnableLong", GroupName = "S9 Trend Continuation", Order = 1)]
		public bool S9EnableLong { get; set; }

		[NinjaScriptProperty]
		[Display(Name = "S9EnableShort", GroupName = "S9 Trend Continuation", Order = 2)]
		public bool S9EnableShort { get; set; }

		[NinjaScriptProperty, Range(1, 200)]
		[Display(Name = "S9FastEMAPeriod", GroupName = "S9 Trend Continuation", Order = 3)]
		public int S9FastEMAPeriod { get; set; }

		[NinjaScriptProperty, Range(2, 200)]
		[Display(Name = "S9SlowEMAPeriod", GroupName = "S9 Trend Continuation", Order = 4)]
		public int S9SlowEMAPeriod { get; set; }

		[NinjaScriptProperty, Range(1, 200)]
		[Display(Name = "S9ATRPeriod", GroupName = "S9 Trend Continuation", Order = 5)]
		public int S9ATRPeriod { get; set; }

		[NinjaScriptProperty, Range(1, 100)]
		[Display(Name = "S9SlopeLookback", GroupName = "S9 Trend Continuation", Order = 6)]
		public int S9SlopeLookback { get; set; }

		[NinjaScriptProperty, Range(1, 100)]
		[Display(Name = "S9ImpulseLookback", GroupName = "S9 Trend Continuation", Order = 7)]
		public int S9ImpulseLookback { get; set; }

		[NinjaScriptProperty, Range(0.0, 20.0)]
		[Display(Name = "S9ImpulseATRMultiplier", GroupName = "S9 Trend Continuation", Order = 8)]
		public double S9ImpulseATRMultiplier { get; set; }

		[NinjaScriptProperty, Range(0.0, 20.0)]
		[Display(Name = "S9MinPriceToFastEMAATR", GroupName = "S9 Trend Continuation", Order = 9)]
		public double S9MinPriceToFastEMAATR { get; set; }

		[NinjaScriptProperty, Range(1, 100)]
		[Display(Name = "S9ExpansionExpiryBars", GroupName = "S9 Trend Continuation", Order = 10)]
		public int S9ExpansionExpiryBars { get; set; }

		[NinjaScriptProperty, Range(1, 100)]
		[Display(Name = "S9MaxPullbackBars", GroupName = "S9 Trend Continuation", Order = 11)]
		public int S9MaxPullbackBars { get; set; }

		[NinjaScriptProperty]
		[Display(Name = "S9AllowSameBarReclaim", GroupName = "S9 Trend Continuation", Order = 12)]
		public bool S9AllowSameBarReclaim { get; set; }

		[NinjaScriptProperty, Range(1, 100)]
		[Display(Name = "S9MaxPullbacksPerSequence", GroupName = "S9 Trend Continuation", Order = 13)]
		public int S9MaxPullbacksPerSequence { get; set; }

		[NinjaScriptProperty]
		[Display(Name = "S9RequireRenewalExtreme", GroupName = "S9 Trend Continuation", Order = 14)]
		public bool S9RequireRenewalExtreme { get; set; }

		[NinjaScriptProperty, Range(1, 100)]
		[Display(Name = "S9SequenceResetBars", GroupName = "S9 Trend Continuation", Order = 15)]
		public int S9SequenceResetBars { get; set; }

		[NinjaScriptProperty, Range(0.0, 1.0)]
		[Display(Name = "S9MinCloseLocation", GroupName = "S9 Trend Continuation", Order = 16)]
		public double S9MinCloseLocation { get; set; }

		[NinjaScriptProperty]
		[Display(Name = "S9RequireDirectionalBody", GroupName = "S9 Trend Continuation", Order = 17)]
		public bool S9RequireDirectionalBody { get; set; }

		[NinjaScriptProperty]
		[Display(Name = "S9EnableContextLogging", GroupName = "S9 Trend Continuation", Order = 18)]
		public bool S9EnableContextLogging { get; set; }

		[NinjaScriptProperty, Range(0.0, double.MaxValue)]
		[Display(Name = "S9MaxEMASeparationATR", Description = "Maximum absolute fast/slow EMA gap divided by confirmation ATR. Zero disables.", GroupName = "S9 Trend Continuation", Order = 19)]
		public double S9MaxEMASeparationATR { get; set; }

		[NinjaScriptProperty, Range(0.0, double.MaxValue)]
		[Display(Name = "S9MaxExpansionATR", Description = "Maximum original expansion displacement divided by its prior ATR. Zero disables.", GroupName = "S9 Trend Continuation", Order = 20)]
		public double S9MaxExpansionATR { get; set; }

		[NinjaScriptProperty, Range(0.0, double.MaxValue)]
		[Display(Name = "S9MaxSlopeATR", Description = "Maximum absolute slow EMA change over S9SlopeLookback divided by confirmation ATR. Zero disables.", GroupName = "S9 Trend Continuation", Order = 21)]
		public double S9MaxSlopeATR { get; set; }

		[NinjaScriptProperty, Range(1, 100)]
		[Display(Name = "S9MinConfirmationBars", Description = "First contact counts as bar one. Early reclaims wait for a new valid close within the original pullback window.", GroupName = "S9 Trend Continuation", Order = 22)]
		public int S9MinConfirmationBars { get; set; }

		// ---- State fields ----
		SMA f, m, s, b;
		ATR a;
		double pv, vol, v, stop, entry, risk, trail, day, buys, exits, fees, runCost, runExit, peak, trough;
		int count, losses, dir, id, bar, start, filled, closed, pt, hit, runs, runClosed, serial;
		bool pending, halt, ready, ticks, exitSent;
		string path;
		Order first, second;
		DateTime opened;

		double Point
		{
			get
			{
				return Instrument.MasterInstrument.PointValue;
			}
		}

		// ---- OnStateChange ----
		protected override void OnStateChange()
		{
			if (State == State.SetDefaults)
			{
				Name = "ESMarketStructurePullbackV3";
				Calculate = Calculate.OnBarClose;
				EntriesPerDirection = 1;
				EntryHandling = EntryHandling.UniqueEntries;
				StopTargetHandling = StopTargetHandling.PerEntryExecution;
				RealtimeErrorHandling = RealtimeErrorHandling.StopCancelClose;
				StartBehavior = StartBehavior.WaitUntilFlat;
				IsExitOnSessionCloseStrategy = true;
				ExitOnSessionCloseSeconds = 30;
				BarsRequiredToTrade = 205;
				IncludeTradeHistoryInBacktest = true;
				IsInstantiatedOnEachOptimizationIteration = true;
				S1First21 = Longs = Shorts = ForwardOnly = Csv = Annotate = true;
				ExpiryBars = 2;
				MaxLosses = 2;
				TradeSize = 2;
				TargetQty = 1;
				TargetR = 2;
				Runner = true;
				BreakEven = true;
				UseVWAP = true;
				Use200 = true;
				MaxTrades = 4;
				DailyLoss = 500;
				ScanAllSetups = ShowDashboard = ShowNearMisses = RequireImpulse = RequireFirstPullback = true;
				UseMovingImpulse = true;
				ImpulseLookback = SlopeLookback = 5;
				ImpulseBreakoutLookback = 10;
				ImpulseATRMultiplier = 1;
				TouchToleranceTicks = 0;
				MinCloseLocation = .65;
				MinRiskATR = .5;
				MaxRiskATR = 1.5;
				EnableS9 = false;
				S9EnableLong = true;
				S9EnableShort = true;
				S9FastEMAPeriod = 10;
				S9SlowEMAPeriod = 21;
				S9ATRPeriod = 14;
				S9SlopeLookback = 3;
				S9ImpulseLookback = 5;
				S9ImpulseATRMultiplier = 0.75;
				S9MinPriceToFastEMAATR = 0.25;
				S9ExpansionExpiryBars = 12;
				S9MaxPullbackBars = 4;
				S9AllowSameBarReclaim = true;
				S9MaxPullbacksPerSequence = 2;
				S9RequireRenewalExtreme = true;
				S9SequenceResetBars = 3;
				S9MinCloseLocation = 0.50;
				S9RequireDirectionalBody = true;
				S9EnableContextLogging = true;
				S9MaxEMASeparationATR = S9MaxExpansionATR = S9MaxSlopeATR = 0;
				S9MinConfirmationBars = 1;
			}
			else if (State == State.DataLoaded)
			{
				longImpulse = new MovingImpulse();
				shortImpulse = new MovingImpulse();
				f = SMA(10);
				m = SMA(21);
				s = SMA(50);
				b = SMA(200);
				a = ATR(14);
				path = Path.Combine(NinjaTrader.Core.Globals.UserDataDir, Name + Guid.NewGuid().ToString("N"));
				LogRow("Signals", "time,campaign,setup,direction,trigger,stop,decision,sma10,sma21,sma50,sma200,vwap,atr");
				LogRow("Executions", "time,campaign,event,name,quantity,price,detail");
				LogRow("Trades", "opened,closed,campaign,setup,direction,qty,avgEntry,avgExit,stop,gross,fees,net,R,runnerGross,mfePoints,maePoints");
				LogRow("Diagnostics", "time,state,bar,sessionBar,window,warm,halt,open,high,low,close,sma10,sma21,sma50,sma200,vwap,atr,touch10,touch21,touch50,S1Long,S1Short,S1,S2,S3,S4,S5,S6,S7,S8,remaining,decision,detail");
				LogRow("SessionSummary", "firstObserved,lastObserved,reason,bars,eligibleBars,setup,scannedDirections,qualified,riskRejected,submissionAttempts,filterFailures");
				if (EnableS9) Init9();
				Print(Name + " loaded; UseMovingImpulse=" + UseMovingImpulse + " CSV=" + Csv + " prefix=" + path);
			}
			else if (State == State.Realtime)
			{
				Print(Name + " REALTIME ForwardOnly=" + ForwardOnly);

				if (!ForwardOnly)
					HaltV3("Historical mode: do not enable for forward trading");
				else
				{
					day = 0;
					count = losses = 0;
				}
			}
			else if (State == State.Terminated && path != null)
				{
				Summary("Terminated");
				if (valid9) Finish9();
			}
		}

		// ---- Halt / logging helpers ----
		string haltReason = "";

		void HaltV3(string reason)
		{
			halt = true;
			haltReason = reason;
			Print(Name + " HALT: " + reason);
		}

		void LogRow(string file, params object[] values)
		{
			if (!Csv)
				return;

			try
			{
				File.AppendAllText(path + file + ".csv", (values.Length == 1 ? (string)values[0] : string.Join(",", Array.ConvertAll(values, x => x is DateTime ? ((DateTime)x).ToString("yyyy-MM-dd HH:mm:ss.fff") : Convert.ToString(x, CultureInfo.InvariantCulture).Replace(',', ';').Replace('\n', ' ').Replace('\r', ' ')))) + Environment.NewLine);
			}
			catch (Exception e)
			{
				if (file == "Diagnostics" || file == "SessionSummary")
					Print(file + ": " + e.Message);
				else
					HaltV3(e.Message);
			}
		}

		// ---- Price helpers ----
		// Direction-signed prices: d = +1 long, d = -1 short (mirrored).
		double H(int d, int i)
		{
			return d > 0 ? High[i] : -Low[i];
		}

		double L(int d, int i)
		{
			return -H(-d, i);
		}

		double C(int d, int i)
		{
			return d * Close[i];
		}

		double Top(int d, int from, int n)
		{
			double x = double.MinValue;

			for (int j = from; j < from + n; j++)
				x = Math.Max(x, H(d, j));

			return x;
		}

		// ---- Signal logic ----
		bool QualifiesImpulse(int d, int j)
		{
			return C(d, j) > Top(d, j + 1, ImpulseBreakoutLookback)
				&& C(d, j) >= d * m[j] + ImpulseATRMultiplier * a[j]
				&& C(d, j) >= L(d, j) + .7 * (H(d, j) - L(d, j));
		}

		// One moving candle per direction. Snapshot the incoming leg for the current
		// signal before consuming the touch or advancing the leg for the next bar.
		sealed class MovingImpulse
		{
			public int Bar = -1, Processed = -1, SignalAge;
			public bool Touched, PriorTouch;
		}

		MovingImpulse longImpulse, shortImpulse;
		readonly ImpulseMarker longImpulseMarker = new ImpulseMarker(), shortImpulseMarker = new ImpulseMarker();

		void AdvanceImpulse(int d, MovingImpulse leg, bool reset)
		{
			if (leg.Processed == CurrentBar)
				return;

			if (reset || leg.Processed != CurrentBar - 1 || CurrentBar - leg.Bar > ImpulseLookback)
			{
				leg.Bar = -1;
				leg.Touched = false;
			}

			leg.Processed = CurrentBar;
			leg.SignalAge = leg.Bar < 0 ? 0 : CurrentBar - leg.Bar;
			leg.PriorTouch = leg.Touched;

			// OHLC cannot order a touch and a new extreme. A touch wins, even if
			// the other signal/risk checks fail or entries are currently blocked.
			if (L(d, 0) <= d * m[0] + TouchToleranceTicks * TickSize)
			{
				if (leg.Bar >= 0)
					leg.Touched = true;
				return;
			}

			if (leg.Bar < 0 || leg.Touched)
			{
				if (!QualifiesImpulse(d, 0))
					return;
			}
			else if (H(d, 0) <= H(d, leg.SignalAge))
				return; // Equal highs/lows do not refresh the clock.

			leg.Bar = CurrentBar;
			leg.Touched = false;
		}

		// S1 uses a single predicate for trading and research. A missing impulse can be bypassed independently.
		bool First21(int d, out double floor, out string detail)
		{
			double h = H(d, 0), l = L(d, 0), c = C(d, 0), y = d * m[0], z = d * s[0], tol = TouchToleranceTicks * TickSize;
			floor = l;
			string bad = "";

			if (h <= l || c < l + MinCloseLocation * (h - l))
				bad += "Close|";

			if (d * f[0] <= y || y <= z)
				bad += "Alignment|";

			if (z <= d * s[SlopeLookback] || y <= d * m[SlopeLookback])
				bad += "Slope|";

			if (UseVWAP && c <= d * v)
				bad += "VWAP|";

			if (Use200 && c <= d * b[0])
				bad += "SMA200|";

			if (l > y + tol)
				bad += "Touch|";

			if (c <= y)
				bad += "Reclaim|";

			if (h - l > 1.5 * a[0])
				bad += "Range|";

			int age = 0;
			bool clean = true;
			if (UseMovingImpulse && RequireImpulse)
			{
				MovingImpulse leg = d > 0 ? longImpulse : shortImpulse;
				age = leg.SignalAge;
				clean = !leg.PriorTouch;
				// Keep floor at this rejection candle's signed low, not a prior swing.
			}
			else
			{
				// Preserve the original prior-touch scan when impulse is bypassed.
				double low = l;

				for (int j = 1; j <= ImpulseLookback; j++)
				{
					if (L(d, j) <= d * m[j] + tol)
						clean = false;

					if (QualifiesImpulse(d, j))
					{
						age = j;
						break;
					}

					low = Math.Min(low, L(d, j));
				}

				if (!UseMovingImpulse && age > 0)
					floor = low;
			}

			if (RequireImpulse && age == 0)
				bad += "Impulse|";

			if (RequireFirstPullback && !clean)
				bad += "PriorTouch|";

			detail = bad + "age=" + age;
			return bad.Length == 0;
		}

		bool Signal(int k, int d, out double floor)
		{
			double h = H(d, 0), l = L(d, 0), c = C(d, 0), t = a[0], x = d * f[0], y = d * m[0], z = d * s[0], w = d * v;
			floor = l;

			if (h <= l || c < l + 0.65 * (h - l))
				return false;

			bool trend = y > z && z > d * s[5] && y > d * m[5] && (!UseVWAP || c > w) && (!Use200 || c > d * b[0]);

			// S2: pullback to SMA10 while holding above SMA21.
			if (k == 2)
			{
				if (!trend || x <= y || l > x || c <= x || h - l > 1.5 * t || l <= y || x - y < .35 * t)
					return false;

				for (int j = 1; j <= 3; j++)
				{
					if (L(d, j) <= d * f[j])
						return false;

					if (C(d, j) > Top(d, j + 1, 10) && C(d, j) >= d * m[j] + a[j] && C(d, j) >= L(d, j) + .7 * (H(d, j) - L(d, j)))
						return true;

					floor = Math.Min(floor, L(d, j));
				}

				return false;
			}

			// S3: failed SMA21 breakdown, price reclaims SMA21.
			if (k == 3)
			{
				floor = -Top(-d, 0, 4);
				return z > d * s[5] && y > z && floor > z && c > y && c > H(d, 1) && C(d, 1) < d * m[1] && (!UseVWAP || c > w);
			}

			// S4: VWAP / SMA50 reclaim after recent weakness.
			if (k == 4)
			{
				if (Math.Abs(w - z) > .5 * t || l > Math.Max(w, z) || c <= Math.Max(w, z))
					return false;

				int weak = 0;

				for (int j = 2; j <= 7; j++)
					if (C(d, j) < Math.Min(w, d * s[j]))
						weak++;

				floor = Math.Min(l, L(d, 1));
				return weak >= 4 && C(d, 1) > Math.Max(w, d * s[1]) && C(d, 1) > Top(d, 2, 3) && H(d, 1) - L(d, 1) >= a[1];
			}

			// S5: failed recovery / reversal back through SMA21/SMA50 zone.
			if (k == 5)
			{
				floor = -Top(-d, 0, 4);
				return d * f[6] < d * m[6] && d * m[6] < d * s[6] && C(d, 2) > d * s[2] && C(d, 2) - floor > 2 * t && l <= Math.Max(y, z) && c > Math.Max(y, z) && c > d * Open[0];
			}

			// S6: SMA compression breakout with immediate retest.
			if (k == 6)
			{
				double level = Top(d, 2, 8);
				int tight = 0;

				for (int j = 2; j <= 7; j++)
					if (Math.Max(f[j], Math.Max(m[j], s[j])) - Math.Min(f[j], Math.Min(m[j], s[j])) < .75 * a[j])
						tight++;

				return tight >= 4 && C(d, 1) > level && H(d, 1) - L(d, 1) >= 1.2 * a[1] && l <= level && c > level && c > Math.Max(x, Math.Max(y, z));
			}

			double prior = -Top(-d, 1, 8);

			if (l >= prior || c <= prior)
				return false;

			// S7: exhaustion sweep far below SMA21 and VWAP, close back up.
			if (k == 7)
				return l < y - 2 * t && l < w && c > H(d, 1) && c > x;

			// S8: range mean reversion toward VWAP.
			int crosses = 0;

			for (int j = 0; j < 15; j++)
				if ((f[j] - m[j]) * (f[j + 1] - m[j + 1]) < 0)
					crosses++;

			return crosses >= 2 && Math.Abs(s[0] - s[5]) < .4 * t && l < w - 1.5 * t && w - h - TickSize >= 1.5 * (h - l + 2 * TickSize);
		}

		// ---- Order / execution handlers ----
		bool Working(Order o)
		{
			return o != null && o.OrderState != OrderState.Cancelled && o.OrderState != OrderState.Filled && o.OrderState != OrderState.Rejected;
		}

		void CancelEntries()
		{
			if (Working(first))
				CancelOrder(first);

			if (Working(second))
				CancelOrder(second);
		}

		protected override void OnOrderUpdate(Order o, double limit, double trigger, int quantity, int done, double average, OrderState status, DateTime time, ErrorCode error, string comment)
		{
			if (o.Name == "PT")
				first = o;

			if (o.Name == "Run")
				second = o;

			LogRow("Executions", time, serial, status, o.Name, quantity, trigger != 0 ? trigger : limit, error + " " + comment);

			if (status == OrderState.Rejected || error != ErrorCode.NoError)
				HaltV3("Order " + error + comment);
		}

		protected override void OnMarketData(MarketDataEventArgs e)
		{
			if (e.MarketDataType != MarketDataType.Last || filled <= closed)
				return;

			double p = dir * e.Price;
			if (id == 9) Observe9(p, e.Time);
			peak = Math.Max(peak, p);
			trough = Math.Min(trough, p);
			ticks = true;
		}

		protected override void OnExecutionUpdate(Execution ex, string executionId, double price, int q, MarketPosition side, string orderId, DateTime time)
		{
			var o = ex.Order;

			if (o == null)
			{
				HaltV3("Unmapped execution: reconcile account");
				return;
			}

			LogRow("Executions", time, serial, "Fill", o.Name, q, price, executionId);

			if (!pending)
			{
				HaltV3("Unexpected fill: reconcile account");
				return;
			}

			fees += ex.Commission;

			if (o.Name == "PT" || o.Name == "Run")
			{
				if (filled == 0)
				{
					opened = time;
					count++;
					peak = trough = dir * price;
					if (id == 9)
					{
						stats9.Fills++;
						best9 = worst9 = time;
						target9 = stopped9 = DateTime.MinValue;
						runnerPeak9 = double.MinValue;
						interior9 = 0;
						sampleTime9 = DateTime.MinValue;
						interiorHigh9 = double.MinValue;
						interiorLow9 = double.MaxValue;
					}
				}

				filled += q;
				buys += price * q;

				if (o.Name == "Run")
				{
					runs += q;
					runCost += price * q;
				}
			}
			else
			{
				if (id == 9)
				{
					Observe9(dir * price, time);
					if (o.FromEntrySignal == "PT" && o.OrderType == OrderType.Limit && hit + q >= pt)
						target9 = time;
					if (o.OrderType == OrderType.StopMarket && stopped9 == DateTime.MinValue && !ready)
						stopped9 = time;
				}
				closed += q;
				exits += price * q;

				if (o.FromEntrySignal == "Run")
				{
					runClosed += q;
					runExit += price * q;
				}

				if (o.FromEntrySignal == "PT" && o.OrderType == OrderType.Limit)
					hit += q;

				if (filled < TradeSize)
					CancelEntries();
			}

			if (id == 9 && (o.Name == "PT" || o.Name == "Run")) Observe9(dir * price, time);
			peak = Math.Max(peak, dir * price);
			trough = Math.Min(trough, dir * price);

			if (closed > filled || filled > TradeSize)
			{
				HaltV3("Quantity mismatch");
				return;
			}

			if (closed == filled)
			{
				double gross = dir * (exits - buys) * Point, net = gross - fees, avg = buys / filled, r = Math.Abs(avg - stop) * filled * Point;
				day += net;
				if (id == 9) Complete9(time, avg, gross, net, r);
				losses = net < 0 ? losses + 1 : 0;
				LogRow("Trades", opened, time, serial, id, dir, filled, avg, exits / closed, stop, gross, fees, net, r > 0 ? net / r : double.NaN, runs == runClosed ? dir * (runExit - runCost) * Point : double.NaN, ticks ? peak - dir * avg : double.NaN, ticks ? dir * avg - trough : double.NaN);

				if (filled < TradeSize)
				{
					// Partial fill: only one entry leg filled (PT or Run) and that
					// contract has now exited cleanly, so the campaign is flat with
					// balanced accounting (closed == filled). Treat it as a completed
					// smaller campaign: the trade is logged above with the actual
					// filled quantity, and any entry leg still working is cancelled;
					// the flat check in OnBarUpdate then clears pending once the
					// cancel confirms, exactly as after a full fill. Halt only when
					// a residual position remains, which means the close is not clean.
					if (Position.MarketPosition == MarketPosition.Flat)
						CancelEntries();
					else
						HaltV3("Incomplete campaign: inspect before restart");
				}

				return;
			}

			if (!ready && hit == pt && runs == TradeSize - pt && runs > runClosed)
			{
				ready = true;
				runnerMark = true;
				if (id == 9) runnerPeak9 = dir * price;

				if (BreakEven)
					Tighten(dir * runCost / runs, price);
			}
		}

		// ---- Tighten ----
		void Tighten(double signed, double last)
		{
			if (exitSent)
				return;

			double p = Instrument.MasterInstrument.RoundToTickSize(dir * signed);

			if (dir * p <= trail)
				return;

			double quote = State == State.Realtime ? (dir > 0 ? GetCurrentBid() : GetCurrentAsk()) : last;

			if (quote <= 0 || dir * p >= dir * quote)
			{
				exitSent = true;

				if (dir > 0)
					ExitLong("TrailExit", "Run");
				else
					ExitShort("TrailExit", "Run");

				return;
			}

			trail = dir * p;
			SetStopLoss("Run", CalculationMode.Price, p, false);
		}

		// ---- Window ----
		bool Window()
		{
			int n = ToTime(Time[0]);
			return StartHHmmss == EndHHmmss || (StartHHmmss < EndHHmmss ? n >= StartHHmmss && n < EndHHmmss : n >= StartHHmmss || n < EndHHmmss);
		}

		// ---- Diagnostics helpers ----
		int observed, eligible;
		DateTime since, lastSeen;
		bool runnerMark, expirySent;
		int[,] totals = new int[9, 4];
		System.Collections.Generic.Dictionary<string, int> failures = new System.Collections.Generic.Dictionary<string, int>();

		void Summary(string reason)
		{
			if (observed == 0)
				return;

			string counts = "";

			foreach (var pair in failures)
				counts += pair.Key + "=" + pair.Value + ";";

			for (int k = 1; k <= 8; k++)
				LogRow("SessionSummary", since, lastSeen, reason, observed, eligible, k, totals[k, 0], totals[k, 1], totals[k, 2], totals[k, 3], k == 1 ? counts : "");

			observed = eligible = 0;
			Array.Clear(totals, 0, totals.Length);
			failures.Clear();
		}

		void Mark(string label, int d, int slot, Brush color)
		{
			if (!Annotate || ChartControl == null)
				return;

			try
			{
				Draw.Text(this, "V3diag" + CurrentBar + "_" + slot + "_" + d, label, 0, (d > 0 ? Low[0] : High[0]) - d * (3 + slot * 4) * TickSize, color);
			}
			catch (Exception e)
			{
				Print(e.Message);
			}
		}

		sealed class ImpulseMarker
		{
			public int Bar = -1;
			public bool Touched;
		}

		void MarkImpulse(int d, MovingImpulse leg, ImpulseMarker marker)
		{
			if (!Annotate || ChartControl == null)
				return;

			// Keep the consumed candle muted until expiry, reset, or replacement.
			int bar = UseMovingImpulse && RequireImpulse && leg.Processed == CurrentBar ? leg.Bar : -1;
			bool touched = bar >= 0 && leg.Touched;
			if (marker.Bar == bar && marker.Touched == touched)
				return;

			string tag = d > 0 ? "V3ImpulseLong" : "V3ImpulseShort";
			try
			{
				if (bar < 0)
					RemoveDrawObject(tag);
				else
				{
					int age = CurrentBar - bar;
					Draw.Text(this, tag, d > 0 ? "IMP L" : "IMP S", age,
						d * (H(d, age) + 3 * TickSize), touched ? Brushes.Gray : d > 0 ? Brushes.LimeGreen : Brushes.Red);
				}

				marker.Bar = bar;
				marker.Touched = touched;
			}
			catch (Exception e)
			{
				Print(e.Message);
			}
		}

		bool Touch(double p)
		{
			return Low[0] <= p && High[0] >= p;
		}

		// S9 first release: opt-in, five-minute, confirmation market entries only.
		// S1-S8 have priority. Direction flags are ANDed with Longs/Shorts.
		// Disable S1-S8 for an isolated test. Context never authorizes an order.
		// All prices in the detector are signed in the trend direction.
		sealed class Sequence9
		{
			public bool DelayLogged;
			public int Direction, Number, Missing, StartBar = -1, ContactBar = -1, Key;
			public double Extreme, Previous, Floor, Depth, Reference, Strength, StartAtr, StartClose, ZoneFast, ZoneSlow;
			public DateTime Expansion, Contact;
			public string DepthClass
			{
				get { return ContactBar < 0 ? "" : Depth > 1 ? "Overshoot" : Depth >= .75 ? "Deep" : Depth >= .25 ? "Normal" : "Shallow"; }
			}
			public void Consume()
			{
				if (ContactBar >= 0)
					Previous = Extreme;
				StartBar = ContactBar = -1;
			}
		}
		sealed class Funnel9
		{
			public int GapBlocked, ExpansionBlocked, SlopeBlocked, Delayed;
			public int Bars, Eligible, Bull, Bear, Neutral, Raw, Starts, Contacts, Expired, Invalid,
				Confirmed, First, Second, Later, Position, Risk, Session, Sent, Fills, Completed;
			public double Net;
		}
		Sequence9 seq9 = new Sequence9();
		Funnel9 stats9 = new Funnel9();
		EMA fast9, slow9, mid9, long9;
		ATR atr9;
		SessionIterator calendar9;
		DateTime tradingDay9;
		TimeZoneInfo central9;
		int key9, activeKey9;
		bool valid9, report9;
		string run9;

		static bool ValidMaximum9(double value)
		{
			return value >= 0 && !double.IsInfinity(value);
		}

		void Init9()
		{
			if (BarsPeriod.BarsPeriodType != BarsPeriodType.Minute || BarsPeriod.Value != 5 ||
				Calculate != Calculate.OnBarClose || S9FastEMAPeriod >= S9SlowEMAPeriod)
			{
				Print(Name + " S9 disabled: requires five-minute bars, OnBarClose and fast EMA period < slow EMA period.");
				return;
			}
			if (Math.Max(S9MinConfirmationBars, S9AllowSameBarReclaim ? 1 : 2) > S9MaxPullbackBars ||
				!ValidMaximum9(S9MaxEMASeparationATR) || !ValidMaximum9(S9MaxExpansionATR) || !ValidMaximum9(S9MaxSlopeATR) ||
				S9MinConfirmationBars < 1)
			{
				Print(Name + " S9 disabled: check nonnegative finite maxima and confirmation window (including same-bar setting).");
				return;
			}
			fast9 = EMA(S9FastEMAPeriod);
			slow9 = EMA(S9SlowEMAPeriod);
			atr9 = S9ATRPeriod == 14 ? a : ATR(S9ATRPeriod);
			mid9 = EMA(50);
			long9 = EMA(200);
			calendar9 = new SessionIterator(Bars);
			if (S9EnableContextLogging)
			{
				try { central9 = TimeZoneInfo.FindSystemTimeZoneById("Central Standard Time"); }
				catch (Exception err) { Print("S9 CT buckets unavailable: " + err.Message); }
			}
			run9 = Path.GetFileName(path);
			valid9 = true;
			Headers9();
		}

		int Environment9()
		{
			double slope = slow9[0] - slow9[S9SlopeLookback];
			return fast9[0] > slow9[0] && slope > 0 ? 1 : fast9[0] < slow9[0] && slope < 0 ? -1 : 0;
		}

		void Discard9(string why)
		{
			if (seq9.StartBar < 0) return;
			if (seq9.ContactBar >= 0)
			{
				if (why == "PullbackExpired") stats9.Expired++;
				else stats9.Invalid++;
			}
			Event9(why);
			seq9.Consume();
		}

		// The sequence is advanced even while the shared order engine is busy.
		// A true result is consumed once by Select9, including blocked confirmations.
		bool Advance9(bool reset, bool warm, string gate)
		{
			bool monitor = !ForwardOnly || State != State.Historical;
			if (reset || tradingDay9 == DateTime.MinValue || (monitor && !report9))
			{
				if (report9 && reset)
				{
					Discard9("SessionReset");
					Finish9();
				}
				calendar9.GetNextSession(Time[0], true);
				tradingDay9 = calendar9.ActualTradingDayExchange;
				if (reset) seq9 = new Sequence9();
				stats9 = new Funnel9();
			}
			report9 = monitor;
			if (S9EnableContextLogging) ContextBar9(reset);
			if (!warm || CurrentBar < Math.Max(S9SlowEMAPeriod + S9SlopeLookback, Math.Max(S9ATRPeriod, S9ImpulseLookback))
				|| !(atr9[1] > 0) || !(atr9[0] > 0) || double.IsNaN(fast9[0] + slow9[0] + slow9[S9SlopeLookback]))
			{
				Discard9("InvalidData");
				return false;
			}
			int d = Environment9();
			stats9.Bars++;
			if (gate == "Open") stats9.Eligible++;
			if (d > 0) stats9.Bull++;
			else if (d < 0) stats9.Bear++;
			else stats9.Neutral++;

			if (seq9.Direction != 0 && seq9.Direction != d)
			{
				Discard9("TrendLost");
				if (d != 0 || ++seq9.Missing >= S9SequenceResetBars)
					seq9 = new Sequence9();
			}
			if (d == 0) return false;
			Sequence9 x = seq9;
			x.Direction = d;
			x.Missing = 0;
			double fast = d * fast9[0], slow = d * slow9[0], c = C(d, 0), h = H(d, 0), l = L(d, 0);
			double reference = -Top(-d, 1, S9ImpulseLookback);
			double strength = (c - reference) / atr9[1];
			bool expansion = c > fast && strength >= S9ImpulseATRMultiplier &&
				c - fast >= S9MinPriceToFastEMAATR * atr9[1];
			if (expansion) stats9.Raw++;
			if (x.StartBar < 0)
			{
				if (expansion && (x.Number == 0 || !S9RequireRenewalExtreme || c > x.Previous))
				{
					x.StartBar = CurrentBar;
					x.Key = ++key9;
					x.Expansion = Time[0];
					x.StartClose = c;
					x.StartAtr = atr9[1];
					x.Extreme = h;
					x.Reference = reference;
					x.Strength = strength;
					stats9.Starts++;
					Event9("Expansion");
				}
				return false;
			}

			if (x.ContactBar < 0)
			{
				if (l > fast || h < slow)
				{
					x.Extreme = Math.Max(x.Extreme, h);
					if (c < slow) Discard9("GapThroughSlow");
					else if (CurrentBar - x.StartBar >= S9ExpansionExpiryBars) Discard9("ExpansionExpired");
					return false;
				}
				// Freeze the pre-contact extreme. Do not count a reclaim high as part of it.
				x.ContactBar = CurrentBar;
				x.DelayLogged = false;
				x.Contact = Time[0];
				x.ZoneFast = fast9[0];
				x.ZoneSlow = slow9[0];
				x.Floor = l;
				x.Depth = 0;
				x.Number++;
				stats9.Contacts++;
				if (x.Number == 1) stats9.First++;
				else if (x.Number == 2) stats9.Second++;
				else stats9.Later++;
			}
			x.Depth = Math.Max(x.Depth, (fast - l) / (fast - slow));
			x.Floor = Math.Min(x.Floor, l);
			int duration = CurrentBar - x.ContactBar + 1;
			if (duration == 1) Event9("Contact");
			if (c < slow)
			{
				Discard9("FailedSlowEMA");
				return false;
			}
			if ((S9AllowSameBarReclaim || duration > 1) && h > l && c > fast &&
				(!S9RequireDirectionalBody || c > d * Open[0]) && (c - l) / (h - l) >= S9MinCloseLocation)
			{
				if (duration >= S9MinConfirmationBars)
				{
					stats9.Confirmed++;
					if (monitor) return true;
					x.Consume();
					return false;
				}
				// An early close does not confirm later by itself or extend the deadline.
				if (!x.DelayLogged)
				{
					x.DelayLogged = true;
					stats9.Delayed++;
					Event9("MinConfirmationBars");
				}
			}
			if (duration >= S9MaxPullbackBars) Discard9("PullbackExpired");
			return false;
		}

		void Select9(string gate, bool cutoff, ref int pick, ref int side, ref double bottom, ref string decision)
		{
			Sequence9 x = seq9;
			int d = x.Direction;
			string blocked = "";
			if (x.Number > S9MaxPullbacksPerSequence) blocked += "SequenceBlocked|";
			if (d > 0 ? !Longs || !S9EnableLong : !Shorts || !S9EnableShort) blocked += "DirectionBlocked|";
			if (cutoff || CurrentBar - start < 8)
			{
				blocked += "SessionBlocked|";
				stats9.Session++;
			}
			if (pick != 0 || gate == "Campaign" || gate == "Position" || pending || Position.MarketPosition != MarketPosition.Flat)
			{
				blocked += pick != 0 ? "HigherPriority|" : "PositionBlocked|";
				stats9.Position++;
			}
			// The signal close is a planning reference only. Fills come from OnExecutionUpdate.
			double distance = C(d, 0) - x.Floor + TickSize, cost = distance * Point * TradeSize;
			string reason = "";
			if (halt) reason += "Halt|";
			if (count >= MaxTrades) reason += "MaxTrades|";
			if (losses >= MaxLosses) reason += "MaxLosses|";
			if (distance < .5 * a[0] || distance > 1.5 * a[0]) reason += "ATR|";
			if (RiskCap > 0 && cost > RiskCap) reason += "RiskCap|";
			if (cost > DailyLoss + day) reason += "DailyBudget|";
			if (reason != "") stats9.Risk++;
			blocked += reason;
			// Evaluate the locked expansion and current EMA geometry once, at confirmation.
			// Keep overlapping reasons, consume the pullback, and leave legacy priority intact.
			if (S9MaxEMASeparationATR > 0 && Math.Abs(fast9[0] - slow9[0]) / atr9[0] > S9MaxEMASeparationATR)
			{
				blocked += "MaxEMASeparationATR|";
				stats9.GapBlocked++;
			}
			if (S9MaxExpansionATR > 0 && x.Strength > S9MaxExpansionATR)
			{
				blocked += "MaxExpansionATR|";
				stats9.ExpansionBlocked++;
			}
			if (S9MaxSlopeATR > 0 && Math.Abs(slow9[0] - slow9[S9SlopeLookback]) / atr9[0] > S9MaxSlopeATR)
			{
				blocked += "MaxSlopeATR|";
				stats9.SlopeBlocked++;
			}
			if (gate != "Open" && blocked == "") blocked = gate;
			if (pick == 0 && blocked != "") decision = "S9 " + blocked.TrimEnd('|');
			int campaign = 0;
			if (blocked == "")
			{
				campaign = ++serial;
				LogRow("Signals", Time[0], serial, 9, d, Close[0], d * (x.Floor - TickSize), "Submit", f[0], m[0], s[0], b[0], v, a[0]);
				if (halt) blocked = "Halt";
				else
				{
					activeKey9 = x.Key;
					pick = 9;
					side = d;
					bottom = x.Floor;
					decision = "S9 " + (d > 0 ? "Long" : "Short") + " Submit";
				}
			}
			Event9(blocked == "" ? "EntryPending" : blocked.TrimEnd('|'), campaign);
			if (S9EnableContextLogging) Context9(campaign);
			x.Consume();
		}

		// Separate research output. A write failure must never interrupt protective orders.
		void Write9(string file, params object[] fields)
		{
			if (!Csv) return;
			try
			{
				string row = fields.Length == 1 ? (string)fields[0] :
					string.Join(",", Array.ConvertAll(fields, value => value is DateTime ?
						((DateTime)value).ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture) :
						Convert.ToString(value, CultureInfo.InvariantCulture).Replace(',', ';').Replace('\r',' ').Replace('\n',' ')));
				File.AppendAllText(path + "S9_" + file + ".csv", row + Environment.NewLine);
			}
			catch (Exception err) { Print("S9 " + file + ": " + err.Message); }
		}

		void Headers9()
		{
			string prefix = "run,instrument,tradingDay,";
			Write9("Setups", prefix + "time,setupId,campaign,direction,event,expansion,reference,expansionClose,expansionATR,strengthATR,extreme,contact,pullback,depth,penetration,duration,contactFast,contactSlow,fast,slow,slope,body,range,closeLocation,plannedStop");
			if (S9EnableContextLogging)
				Write9("Context", prefix + "time,setupId,campaign,direction,centralTime,bucket,weekday,atr,emaFast,emaSlow,slope,spread,spreadATR,d50,d50ATR,d200,d200ATR,dVWAP,dVWAPATR,last15,fast15,slow15,atr15,agreement15,pullback,depth,strengthATR");
			Write9("SessionSummary", prefix + "bars,eligible,bull,bear,neutral,rawExpansionBars,expansions,contacts,expiredPullbacks,invalidPullbacks,confirmed,pb1,pb2,later,positionBlocked,riskBlocked,sessionBlocked,submitted,filled,completed,net,gapBlocked,expansionBlocked,slopeBlocked,delayedPullbacks,maxEMASeparationATR,maxExpansionATR,maxSlopeATR,minConfirmationBars,allowSameBarReclaim");
			Write9("Excursions", prefix + "setupId,campaign,opened,closed,direction,qty,avgEntry,avgExit,stop,initialPoints,initialTicks,riskPerContract,totalRisk,gross,commission,net,campaignR,resolution,mfePoints,maePoints,mfeR,maeR,mfeSeconds,maeSeconds,targetSeconds,stopSeconds,runnerMfePoints,givebackPoints,interiorBars,interiorMfePoints,interiorMaePoints,interiorMfeR,interiorMaeR");
		}

		void Finish9()
		{
			if (!report9) return;
			Funnel9 t = stats9;
			Write9("SessionSummary", run9, Instrument.FullName, tradingDay9, t.Bars, t.Eligible, t.Bull, t.Bear, t.Neutral,
				t.Raw, t.Starts, t.Contacts, t.Expired, t.Invalid, t.Confirmed, t.First, t.Second, t.Later, t.Position,
				t.Risk, t.Session, t.Sent, t.Fills, t.Completed, t.Net, t.GapBlocked, t.ExpansionBlocked, t.SlopeBlocked, t.Delayed,
				S9MaxEMASeparationATR, S9MaxExpansionATR, S9MaxSlopeATR, S9MinConfirmationBars, S9AllowSameBarReclaim);
			report9 = false;
		}

		void Event9(string action, int campaign = 0)
		{
			if (!report9 || !Csv) return;
			Sequence9 x = seq9;
			int d = x.Direction;
			bool touched = x.ContactBar >= 0;
			double range = High[0] - Low[0];
			Write9("Setups", run9, Instrument.FullName, tradingDay9, Time[0], x.Key, campaign, d, action,
				x.Expansion, d*x.Reference, d*x.StartClose, x.StartAtr, x.Strength, d*x.Extreme,
				touched ? (object)x.Contact : "", touched ? x.Number : x.Number+1, x.DepthClass,
				touched ? x.Depth : double.NaN, touched ? CurrentBar-x.ContactBar+1 : 0,
				touched ? x.ZoneFast : double.NaN, touched ? x.ZoneSlow : double.NaN,
				fast9[0], slow9[0], slow9[0]-slow9[S9SlopeLookback], Close[0]-Open[0], range,
				range > 0 ? (C(d,0)-L(d,0))/range : double.NaN, touched ? d*(x.Floor-TickSize) : double.NaN);
		}

		// Aggregate only three contiguous closed five-minute bars. No added BarsInProgress
		// events or changes to the primary order fill series. Use the last completed quarter.
		int count15, parts15;
		double high15, low15, close15, fast15, slow15, atr15;
		DateTime last15;
		void ContextBar9(bool reset)
		{
			if (reset) parts15 = 0;
			int minute = Time[0].Minute % 15;
			if (minute == 5)
			{
				high15 = High[0];
				low15 = Low[0];
				parts15 = 1;
				return;
			}
			if (parts15 == 0 || Time[0] - Time[1] != TimeSpan.FromMinutes(5) ||
				(parts15 == 1 ? minute != 10 : minute != 0))
			{
				parts15 = 0;
				return;
			}
			high15 = Math.Max(high15, High[0]);
			low15 = Math.Min(low15, Low[0]);
			if (++parts15 != 3) return;
			parts15 = 0;
			double tr = high15 - low15;
			if (count15 > 0) tr = Math.Max(tr, Math.Max(high15-close15, close15-low15));
			close15 = Close[0];
			last15 = Time[0];
			count15++;
			atr15 += (tr-atr15)/Math.Min(count15, S9ATRPeriod);
			fast15 = count15 == 1 ? close15 : fast15 + 2.0*(close15-fast15)/(1+S9FastEMAPeriod);
			slow15 = count15 == 1 ? close15 : slow15 + 2.0*(close15-slow15)/(1+S9SlowEMAPeriod);
		}
		string Bucket9(DateTime central)
		{
			int n = central.Hour*100 + central.Minute;
			return n >= 1700 ? "Evening" : n < 600 ? "Overnight" : n < 800 ? "EarlyMorning" :
				n < 830 ? "PreOpen" : n < 930 ? "OpeningHour" : n < 1100 ? "Morning" :
				n < 1300 ? "Midday" : n < 1430 ? "Afternoon" : n < 1500 ? "Closing" : n < 1600 ? "Late" : "Other";
		}
		void Context9(int campaign)
		{
			if (!Csv) return;
			DateTime ct = DateTime.MinValue;
			if (central9 != null)
			{
				try
				{
					ct = TimeZoneInfo.ConvertTime(DateTime.SpecifyKind(Time[0], DateTimeKind.Unspecified),
						NinjaTrader.Core.Globals.GeneralOptions.TimeZoneInfo, central9);
				}
				catch (ArgumentException err) { Print("S9 CT timestamp unavailable: " + err.Message); }
			}
			bool hasTime = ct != DateTime.MinValue;
			double t = atr9[0], spread = fast9[0]-slow9[0], p = Close[0],
				dm = p-mid9[0], dl = p-long9[0], dv = p-v;
			bool have = count15 >= Math.Max(S9SlowEMAPeriod,S9ATRPeriod) && last15 <= Time[0] &&
				Time[0]-last15 < TimeSpan.FromMinutes(15);
			Write9("Context", run9, Instrument.FullName, tradingDay9, Time[0], seq9.Key, campaign, seq9.Direction,
				hasTime ? (object)ct : "", hasTime ? Bucket9(ct) : "Unavailable",
				hasTime ? ct.DayOfWeek.ToString() : "", t, fast9[0], slow9[0], slow9[0]-slow9[S9SlopeLookback],
				spread, spread/t, dm, dm/t, dl, dl/t, dv, dv/t, have ? (object)last15 : "",
				have ? fast15 : double.NaN, have ? slow15 : double.NaN, have ? atr15 : double.NaN,
				have ? Math.Sign(fast15-slow15)*seq9.Direction : double.NaN, seq9.Number, seq9.DepthClass, seq9.Strength);
		}

		DateTime best9, worst9, target9, stopped9;
		double runnerPeak9;

		// Conservative lower bounds for runs without Last events. Exclude both
		// boundary bars. Buffer until a later timestamp proves the bar is interior.
		int interior9;
		DateTime sampleTime9;
		double sampleHigh9, sampleLow9, interiorHigh9, interiorLow9;

		void FlushInterior9(DateTime until)
		{
			if (sampleTime9 == DateTime.MinValue || sampleTime9 >= until) return;
			interiorHigh9 = Math.Max(interiorHigh9, sampleHigh9);
			interiorLow9 = Math.Min(interiorLow9, sampleLow9);
			interior9++;
			sampleTime9 = DateTime.MinValue;
		}

		void SampleInterior9()
		{
			FlushInterior9(Time[0]);
			if (Time[1] < opened || Time[0] <= opened || Time[0] - Time[1] != TimeSpan.FromMinutes(5)) return;
			sampleTime9 = Time[0];
			sampleHigh9 = H(dir, 0);
			sampleLow9 = L(dir, 0);
		}
		double Seconds9(DateTime when)
		{
			return when == DateTime.MinValue ? double.NaN : (when-opened).TotalSeconds;
		}
		void Observe9(double signed, DateTime when)
		{
			if (signed > peak) best9 = when;
			if (signed < trough) worst9 = when;
			if (ready && runs > runClosed) runnerPeak9 = Math.Max(runnerPeak9, signed);
		}
		void Complete9(DateTime when, double avg, double gross, double net, double exposure)
		{
			FlushInterior9(when);
			double barMfe = interior9 > 0 ? Math.Max(0, interiorHigh9 - dir*avg) : double.NaN;
			double barMae = interior9 > 0 ? Math.Max(0, dir*avg - interiorLow9) : double.NaN;
			stats9.Completed++;
			stats9.Net += net;
			double unit = Math.Abs(avg-stop), favorable = ticks ? peak-dir*avg : double.NaN,
				adverse = ticks ? dir*avg-trough : double.NaN;
			Write9("Excursions", run9, Instrument.FullName, tradingDay9, activeKey9, serial, opened, when, dir,
				filled, avg, exits/closed, stop, unit, unit/TickSize, unit*Point, exposure, gross, fees, net,
				exposure > 0 ? net/exposure : double.NaN, ticks ? "LastEvents" : "Unavailable", favorable, adverse,
				unit > 0 ? favorable/unit : double.NaN, unit > 0 ? adverse/unit : double.NaN,
				ticks ? Seconds9(best9) : double.NaN, ticks ? Seconds9(worst9) : double.NaN,
				Seconds9(target9), Seconds9(stopped9), ticks && ready && runs > 0 ? runnerPeak9-dir*runCost/runs : double.NaN,
				favorable-dir*(exits/closed-avg), interior9, barMfe, barMae,
				unit > 0 ? barMfe/unit : double.NaN, unit > 0 ? barMae/unit : double.NaN);
		}

		// ---- OnBarUpdate ----
		protected override void OnBarUpdate()
		{
			if (id == 9 && filled > closed && CurrentBar > 0) SampleInterior9();
			bool reset = Bars.IsFirstBarOfSession || CurrentBar == 0;

			if (reset)
			{
				Summary("Rollover");
				pv = vol = day = 0;
				start = CurrentBar;
				count = losses = 0;
			}

			pv += Volume[0] * (High[0] + Low[0] + Close[0]) / 3;
			vol += Volume[0];

			if (vol > 0)
				v = pv / vol;

			// Seed the leg from completed history even in forward-only mode.
			// No order, P&L or CSV evaluation is enabled by this warmup.
			if (UseMovingImpulse && RequireImpulse && CurrentBar >= ImpulseBreakoutLookback
				&& CurrentBar >= 20 && a[0] > 0)
			{
				AdvanceImpulse(1, longImpulse, reset);
				AdvanceImpulse(-1, shortImpulse, reset);
			}

			if (ForwardOnly && State == State.Historical)
			{
				if (valid9) Advance9(reset, CurrentBar >= 205 && vol > 0 && a[0] > 0, "History");
				return;
			}

			MarkImpulse(1, longImpulse, longImpulseMarker);
			MarkImpulse(-1, shortImpulse, shortImpulseMarker);

			if (observed++ == 0)
				since = Time[0];

			lastSeen = Time[0];
			bool warm = CurrentBar >= 205 && vol > 0 && a[0] > 0;
			bool cutoff = reset || Bars.IsLastBarOfSession || !Window();
			string gate = !warm ? "Warmup/volume/ATR" : pending ? "Campaign" : cutoff ? "Session/window" : CurrentBar - start < 8 ? "First8" : Position.MarketPosition != MarketPosition.Flat ? "Position" : count >= MaxTrades ? "MaxTrades" : losses >= MaxLosses ? "MaxLosses" : day <= -DailyLoss ? "DailyLoss" : "Open";

			if (halt)
				gate = "HALT " + haltReason;

			string decision = gate == "Open" ? "No enabled match" : gate, notes = "", up = "NA", down = "NA";
			string[] scan = new string[9];
			bool[] enabled = { false, S1First21, S2Momentum10, S3Reclaim21, S4VWAP50, S5Recovery, S6Compression, S7Exhaustion, S8MeanReversion };

			try
			{
				if (runnerMark)
				{
					Mark("Runner active", dir, 10, Brushes.Orchid);
					runnerMark = false;
				}

				if (!warm)
				{
					if (valid9) Advance9(reset, false, gate);
					return;
				}

				if (pending)
				{
					bool exp = CurrentBar - bar >= ExpiryBars;

					if (exp && !expirySent && (Working(first) || Working(second)))
					{
						expirySent = true;
						notes = "Expiry cancel requested #" + serial;
						Mark("x Expiry request", dir, 9, Brushes.Gray);
					}

					// Cancel only residual S9 entry orders. Never use the trend to exit a filled position.
					bool invalid9 = id == 9 && filled < TradeSize &&
						(Environment9() != dir || C(dir, 0) < dir * slow9[0] || losses >= MaxLosses ||
						 day <= -DailyLoss || (filled == 0 && count >= MaxTrades));
					if (cutoff || halt || exp || invalid9 || L(dir, 0) <= dir * stop)
						CancelEntries();

					if (filled > closed)
					{
						if (ready && runs > runClosed)
							Tighten(dir * f[0] - TickSize, Close[0]);
					}
					else if (!Working(first) && !Working(second) && Position.MarketPosition == MarketPosition.Flat)
					{
						if ((first == null || TradeSize > pt && second == null) && filled == 0)
							HaltV3("Missing entry acknowledgement");

						pending = false;
					}
				}

				bool confirmed9 = valid9 && Advance9(reset, warm, gate);
				if (gate == "Open")
					eligible++;

				int pick = 0, side = 0;
				double bottom = 0;

				for (int k = 1; k <= 8; k++)
					if (enabled[k] || ScanAllSetups)
						for (int d = 1; d >= -1; d -= 2)
						{
							bool allowed = enabled[k] && (d > 0 ? Longs : Shorts);

							if (!allowed && !ScanAllSetups)
								continue;

							double low;
							string why = "", tag = d > 0 ? "L" : "S";
							totals[k, 0]++;
							bool ok = k == 1 ? First21(d, out low, out why) : Signal(k, d, out low);

							if (k == 1)
							{
								if (d > 0)
									up = why;
								else
									down = why;

								string[] parts = why.Split('|');

								for (int i = 0; i < parts.Length - 1; i++)
								{
									string key = tag + parts[i];
									int n;
									failures.TryGetValue(key, out n);
									failures[key] = n + 1;
								}

								if (ShowNearMisses && allowed && !ok && parts.Length <= 3)
									Mark("S1 " + why, d, 0, Brushes.Gold);
							}

							if (!ok)
							{
								scan[k] += tag + ":Fail;";
								continue;
							}

							totals[k, 1]++;
							double distance = H(d, 0) + TickSize - low + TickSize, cost = distance * Point * TradeSize;
							string reason = distance < (k == 1 ? MinRiskATR : .5) * a[0] || distance > (k == 1 ? MaxRiskATR : 1.5) * a[0] ? "ATR" : RiskCap > 0 && cost > RiskCap ? "RiskCap" : cost > DailyLoss + day ? "DailyBudget" : "Submit";

							if (reason != "Submit")
								totals[k, 2]++;

							scan[k] += tag + ":" + (allowed ? "" : "Shadow-") + (reason == "Submit" ? "Pass" : reason) + " $" + cost.ToString("F2", CultureInfo.InvariantCulture) + ";";

							if (!allowed)
							{
								if (ShowNearMisses)
									Mark("◆ S" + k, d, k, Brushes.DodgerBlue);

								continue;
							}

							if (gate != "Open" || pick != 0 || halt)
								continue;

							LogRow("Signals", Time[0], ++serial, k, d, d * (H(d, 0) + TickSize), d * (low - TickSize), reason, f[0], m[0], s[0], b[0], v, a[0]);
							decision = "S" + k + tag + " " + reason;

							if (reason != "Submit")
							{
								Mark(decision, d, k, Brushes.Orange);
								continue;
							}

							pick = k;
							side = d;
							bottom = low;
						}

				if (confirmed9)
					Select9(gate, cutoff, ref pick, ref side, ref bottom, ref decision);
				if (pick == 0 || halt)
					return;

				{
					int k = pick, d = side;
					double e = k == 9 ? C(d, 0) : H(d, 0) + TickSize, r = e - bottom + TickSize;
					expirySent = false;
					dir = d;
					id = k;
					entry = d * e;
					stop = d * (bottom - TickSize);
					trail = d * stop;
					risk = r;
					bar = CurrentBar;
					pt = Runner ? Math.Min(TargetQty, TradeSize) : TradeSize;
					filled = closed = hit = runs = runClosed = 0;
					buys = exits = fees = runCost = runExit = 0;
					ready = ticks = exitSent = false;
					first = second = null;
					pending = true;
					double targetTicks = Math.Max(1, Math.Round(TargetR * risk / TickSize));
					Mark((d > 0 ? "↑" : "↓") + " S" + id + " E " + entry + " SL " + stop + " PT " + (entry + d * targetTicks * TickSize) + " Run " + (TradeSize - pt), d, k, d > 0 ? Brushes.LimeGreen : Brushes.Red);
					SetStopLoss("PT", CalculationMode.Price, stop, false);
					SetProfitTarget("PT", CalculationMode.Ticks, targetTicks);

					if (TradeSize > pt)
						SetStopLoss("Run", CalculationMode.Price, stop, false);

					if (k == 9)
					{
						stats9.Sent++;
						if (d > 0)
							EnterLong(pt, "PT");
						else
							EnterShort(pt, "PT");
						if (!halt && TradeSize > pt && closed == 0)
						{
							if (d > 0)
								EnterLong(TradeSize - pt, "Run");
							else
								EnterShort(TradeSize - pt, "Run");
						}
						return;
					}
					totals[k, 3]++;

					if (d > 0)
						EnterLongStopMarket(0, true, pt, entry, "PT");
					else
						EnterShortStopMarket(0, true, pt, entry, "PT");

					if (!halt && TradeSize > pt && closed == 0)
					{
						if (d > 0)
							EnterLongStopMarket(0, true, TradeSize - pt, entry, "Run");
						else
							EnterShortStopMarket(0, true, TradeSize - pt, entry, "Run");
					}
				}
			}
			finally
			{
				if (halt)
					decision = "HALT " + haltReason;

				LogRow("Diagnostics", Time[0], State, CurrentBar, CurrentBar - start, Window(), warm, halt, Open[0], High[0], Low[0], Close[0], f[0], m[0], s[0], b[0], vol > 0 ? v : double.NaN, a[0], Touch(f[0]), Touch(m[0]), Touch(s[0]), up, down, scan[1], scan[2], scan[3], scan[4], scan[5], scan[6], scan[7], scan[8], DailyLoss + day, decision, notes);

				if (State == State.Realtime && (observed == 1 || observed % 12 == 0))
					Print(Name + " heartbeat " + Time[0] + " " + decision);

				if (ShowDashboard && ChartControl != null)
					try
					{
						Draw.TextFixed(this, "V3Status", Name + " | " + State + " " + Time[0] + "\n" + decision + " | bars " + (CurrentBar + 1) + " session " + (CurrentBar - start + 1) + " warm " + warm + "\n10/21/50/200 " + f[0].ToString("F2") + " / " + m[0].ToString("F2") + " / " + s[0].ToString("F2") + " / " + b[0].ToString("F2") + "\nVWAP " + v.ToString("F2") + " ATR " + a[0].ToString("F2") + "\nS1 L failures: " + up + "\nS1 S failures: " + down + "\nTrades " + count + "/" + MaxTrades + " losses " + losses + "/" + MaxLosses + " PnL " + day + " remaining " + (DailyLoss + day) + " entries " + ((Working(first) ? 1 : 0) + (Working(second) ? 1 : 0)), TextPosition.TopRight);
					}
					catch (Exception err)
					{
						Print(err.Message);
					}

				if (Bars.IsLastBarOfSession)
				{
					Summary("SessionEnd");
					if (valid9 && report9)
					{
						Discard9("SessionEnd");
						Finish9();
					}
				}
			}
		}
	}
}
