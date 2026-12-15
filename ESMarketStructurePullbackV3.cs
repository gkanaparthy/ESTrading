// ---- Using / namespace ----
using System;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.IO;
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
			}
			else if (State == State.DataLoaded)
			{
				f = SMA(10);
				m = SMA(21);
				s = SMA(50);
				b = SMA(200);
				a = ATR(14);
				path = Path.Combine(NinjaTrader.Core.Globals.UserDataDir, Name + Guid.NewGuid().ToString("N"));
				LogRow("Signals", "time,campaign,setup,direction,trigger,stop,decision,sma10,sma21,sma50,sma200,vwap,atr");
				LogRow("Executions", "time,campaign,event,name,quantity,price,detail");
				LogRow("Trades", "opened,closed,campaign,setup,direction,qty,avgEntry,avgExit,stop,gross,fees,net,R,runnerGross,mfePoints,maePoints");
			}
			else if (State == State.Realtime)
			{
				if (!ForwardOnly)
				{
					halt = true;
					Print("Historical mode: do not enable for forward trading");
				}
				else
				{
					day = 0;
					count = losses = 0;
				}
			}
		}

		// ---- Logging helper ----
		void LogRow(string file, params object[] values)
		{
			if (!Csv)
				return;

			try
			{
				File.AppendAllText(path + file + ".csv", string.Join(",", Array.ConvertAll(values, x => x is DateTime ? ((DateTime)x).ToString("yyyy-MM-dd HH:mm:ss.fff") : Convert.ToString(x, CultureInfo.InvariantCulture).Replace(',', ';'))) + Environment.NewLine);
			}
			catch (Exception e)
			{
				halt = true;
				Print(e.Message);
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
		bool Signal(int k, int d, out double floor)
		{
			double h = H(d, 0), l = L(d, 0), c = C(d, 0), t = a[0], x = d * f[0], y = d * m[0], z = d * s[0], w = d * v;
			floor = l;

			if (h <= l || c < l + 0.65 * (h - l))
				return false;

			bool trend = y > z && z > d * s[5] && y > d * m[5] && (!UseVWAP || c > w) && (!Use200 || c > d * b[0]);

			// S1: first pullback to SMA21 after a recent impulse.
			// S2: pullback to SMA10 while holding above SMA21.
			if (k == 1 || k == 2)
			{
				double line = k == 1 ? y : x;

				if (!trend || x <= y || l > line || c <= line || h - l > 1.5 * t)
					return false;

				if (k == 2 && (l <= y || x - y < .35 * t))
					return false;

				for (int j = 1; j <= (k == 1 ? 5 : 3); j++)
				{
					double refLine = d * (k == 1 ? m[j] : f[j]);

					if (L(d, j) <= refLine)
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
			{
				halt = true;
				Print("V3 halted: " + error + comment);
			}
		}

		protected override void OnMarketData(MarketDataEventArgs e)
		{
			if (e.MarketDataType != MarketDataType.Last || filled <= closed)
				return;

			double p = dir * e.Price;
			peak = Math.Max(peak, p);
			trough = Math.Min(trough, p);
			ticks = true;
		}

		protected override void OnExecutionUpdate(Execution ex, string executionId, double price, int q, MarketPosition side, string orderId, DateTime time)
		{
			var o = ex.Order;

			if (o == null)
			{
				halt = true;
				Print("Unmapped execution: reconcile account");
				return;
			}

			LogRow("Executions", time, serial, "Fill", o.Name, q, price, executionId);

			if (!pending)
			{
				halt = true;
				Print("Unexpected fill: reconcile account");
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

			peak = Math.Max(peak, dir * price);
			trough = Math.Min(trough, dir * price);

			if (closed > filled || filled > TradeSize)
			{
				halt = true;
				Print("Quantity mismatch");
				return;
			}

			if (closed == filled)
			{
				double gross = dir * (exits - buys) * Point, net = gross - fees, avg = buys / filled, r = Math.Abs(avg - stop) * filled * Point;
				day += net;
				losses = net < 0 ? losses + 1 : 0;
				LogRow("Trades", opened, time, serial, id, dir, filled, avg, exits / closed, stop, gross, fees, net, r > 0 ? net / r : double.NaN, runs == runClosed ? dir * (runExit - runCost) * Point : double.NaN, ticks ? peak - dir * avg : double.NaN, ticks ? dir * avg - trough : double.NaN);

				if (filled < TradeSize)
				{
					halt = true;
					Print("Incomplete campaign: inspect before restart");
				}

				return;
			}

			if (!ready && hit == pt && runs == TradeSize - pt && runs > runClosed)
			{
				ready = true;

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

		// ---- OnBarUpdate ----
		protected override void OnBarUpdate()
		{
			bool reset = Bars.IsFirstBarOfSession || CurrentBar == 0;

			if (reset)
			{
				pv = vol = day = 0;
				start = CurrentBar;
				count = losses = 0;
			}

			pv += Volume[0] * (High[0] + Low[0] + Close[0]) / 3;
			vol += Volume[0];

			if (vol <= 0)
				return;

			v = pv / vol;

			if (CurrentBar < 205 || a[0] <= 0 || (ForwardOnly && State == State.Historical))
				return;

			bool cutoff = reset || Bars.IsLastBarOfSession || !Window();

			if (pending)
			{
				if (cutoff || halt || CurrentBar - bar >= ExpiryBars || L(dir, 0) <= dir * stop)
					CancelEntries();

				if (filled > closed)
				{
					if (ready && runs > runClosed)
						Tighten(dir * f[0] - TickSize, Close[0]);

					return;
				}

				if (Working(first) || Working(second) || Position.MarketPosition != MarketPosition.Flat)
					return;

				if ((first == null || TradeSize > pt && second == null) && filled == 0)
				{
					halt = true;
					Print("Missing entry acknowledgement");
				}

				pending = false;
				return;
			}

			if (halt || cutoff || CurrentBar - start < 8 || Position.MarketPosition != MarketPosition.Flat || count >= MaxTrades || losses >= MaxLosses || day <= -DailyLoss)
				return;

			bool[] enabled = { false, S1First21, S2Momentum10, S3Reclaim21, S4VWAP50, S5Recovery, S6Compression, S7Exhaustion, S8MeanReversion };

			for (int k = 1; k <= 8; k++)
				if (enabled[k])
					for (int d = 1; d >= -1; d -= 2)
					{
						double bottom;

						if ((d > 0 ? !Longs : !Shorts) || !Signal(k, d, out bottom))
							continue;

						double e = H(d, 0) + TickSize, r = e - bottom + TickSize, cost = r * Point * TradeSize;
						string reason = r < .5 * a[0] || r > 1.5 * a[0] ? "ATR" : RiskCap > 0 && cost > RiskCap ? "RiskCap" : cost > DailyLoss + day ? "DailyBudget" : "Submit";
						LogRow("Signals", Time[0], ++serial, k, d, d * e, d * (bottom - TickSize), reason, f[0], m[0], s[0], b[0], v, a[0]);

						if (reason != "Submit" || halt)
							continue;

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

						if (Annotate && ChartControl != null)
							Draw.Text(this, "V3" + serial, "S" + id + " E " + entry + " SL " + stop + " PT " + (entry + d * targetTicks * TickSize) + " Run " + (TradeSize - pt), 0, stop);

						SetStopLoss("PT", CalculationMode.Price, stop, false);
						SetProfitTarget("PT", CalculationMode.Ticks, targetTicks);

						if (TradeSize > pt)
							SetStopLoss("Run", CalculationMode.Price, stop, false);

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

						return;
					}
		}
	}
}
