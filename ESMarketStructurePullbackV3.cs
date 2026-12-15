using System;
using System.ComponentModel.DataAnnotations;
using NinjaTrader.Cbi;
using NinjaTrader.NinjaScript;
using NinjaTrader.NinjaScript.Indicators;
namespace NinjaTrader.NinjaScript.Strategies {
// Research version: completed 5 minute bars. Bits 1,2,4,8,16,32,64,128 select setups 1..8.
public class ESMarketStructurePullbackV3 : Strategy {
 [NinjaScriptProperty,Range(1,255)] public int SetupMask {get;set;}
 [NinjaScriptProperty,Range(1,100)] public int TradeSize {get;set;}
 [NinjaScriptProperty,Range(1,100)] public int TargetQty {get;set;}
 [NinjaScriptProperty,Range(0.1,20.0)] public double TargetR {get;set;}
 [NinjaScriptProperty] public bool Runner {get;set;}
 [NinjaScriptProperty] public bool BreakEven {get;set;}
 [NinjaScriptProperty] public bool Use200 {get;set;}
 [NinjaScriptProperty] public bool UseVWAP {get;set;}
 [NinjaScriptProperty] public bool Csv {get;set;}
 [NinjaScriptProperty,Range(0.0,1000000.0)] public double RiskCap {get;set;}
 [NinjaScriptProperty,Range(1,100)] public int MaxTrades {get;set;}
 [NinjaScriptProperty,Range(1.0,1000000.0)] public double DailyLoss {get;set;}
 SMA f,m,s,b; ATR a; double pv,vol,v,baseP,lastP,stop,entry,risk,hi,lo,trail; int count,losses,dir,id,armed,qty,bar,start; bool active,split; string path;
 double P {get{return SystemPerformance.AllTrades.TradesPerformance.Currency.CumProfit;}}
 protected override void OnStateChange(){
 if(State==State.SetDefaults){Name="ESMarketStructurePullbackV3"; Calculate=Calculate.OnBarClose; EntriesPerDirection=2; EntryHandling=EntryHandling.UniqueEntries; StopTargetHandling=StopTargetHandling.PerEntryExecution; IsExitOnSessionCloseStrategy=true; ExitOnSessionCloseSeconds=30; BarsRequiredToTrade=205; IncludeTradeHistoryInBacktest=true; SetupMask=1; TradeSize=2; TargetQty=1; TargetR=2; Runner=true; BreakEven=true; UseVWAP=true; Use200=true; MaxTrades=4; DailyLoss=500; RiskCap=0; Csv=false;}
 else if(State==State.DataLoaded){f=SMA(10);m=SMA(21);s=SMA(50);b=SMA(200);a=ATR(14);path=System.IO.Path.Combine(NinjaTrader.Core.Globals.UserDataDir,Name+Guid.NewGuid().ToString("N")+".csv"); if(Csv) System.IO.File.WriteAllText(path,"signalBar,exitObserved,setup,side,qty,entry,initialStop,pnl,mfePoints,maePoints\n");}
 }
 // Work in signed prices: same conditions for both directions.
 double H(int d,int i){return d>0?High[i]:-Low[i];} double L(int d,int i){return -H(-d,i);} double C(int d,int i){return d*Close[i];}
 double Top(int d,int from,int n){double x=double.MinValue;for(int j=from;j<from+n;j++)x=Math.Max(x,H(d,j));return x;}
 bool Signal(int k,int d,out double floor){
 double h=H(d,0),l=L(d,0),c=C(d,0),t=a[0],x=d*f[0],y=d*m[0],z=d*s[0],w=d*v;floor=l;
 if(h<=l||c<l+0.65*(h-l))return false;
 bool trend=y>z && z>d*s[5] && y>d*m[5] && (!UseVWAP||c>w) && (!Use200||c>d*b[0]);
 if(k==1||k==2){double line=k==1?y:x;if(!trend||x<=y||l>line||c<=line||h-l>1.5*t)return false;
 if(k==2&&(l<=y||x-y<.35*t))return false;
 for(int j=1;j<= (k==1?5:3);j++){double refLine=d*(k==1?m[j]:f[j]);if(L(d,j)<=refLine)return false;
 if(C(d,j)>Top(d,j+1,10)&&C(d,j)>=d*m[j]+a[j] && C(d,j)>=L(d,j)+.7*(H(d,j)-L(d,j)))return true;floor=Math.Min(floor,L(d,j));}return false;}
 if(k==3){floor=-Top(-d,0,4);return z>d*s[5]&&y>z&&floor>z&&c>y&&c>H(d,1)&&C(d,1)<d*m[1]&&(!UseVWAP||c>w);}
 if(k==4){if(Math.Abs(w-z)>.5*t||l>Math.Max(w,z)||c<=Math.Max(w,z))return false;int weak=0;for(int j=2;j<=7;j++)if(C(d,j)<Math.Min(w,d*s[j]))weak++;floor=Math.Min(l,L(d,1));return weak>=4&&C(d,1)>Math.Max(w,d*s[1])&&C(d,1)>Top(d,2,3)&&H(d,1)-L(d,1)>=a[1];}
 if(k==5){floor=-Top(-d,0,4);return d*f[6]<d*m[6]&&d*m[6]<d*s[6]&&C(d,2)>d*s[2]&&C(d,2)-floor>2*t&&l<=Math.Max(y,z)&&c>Math.Max(y,z)&&c>d*Open[0];}
 if(k==6){double level=Top(d,2,8);int tight=0;for(int j=2;j<=7;j++)if(Math.Max(f[j],Math.Max(m[j],s[j]))-Math.Min(f[j],Math.Min(m[j],s[j]))<.75*a[j])tight++;return tight>=4&&C(d,1)>level&&H(d,1)-L(d,1)>=1.2*a[1]&&l<=level&&c>level&&c>Math.Max(x,Math.Max(y,z));}
 double prior=-Top(-d,1,8);if(l>=prior||c<=prior)return false;
 if(k==7)return l<y-2*t&&l<w&&c>H(d,1)&&c>x;
 int crosses=0;for(int j=0;j<15;j++)if((f[j]-m[j])*(f[j+1]-m[j+1])<0)crosses++;return crosses>=2&&Math.Abs(s[0]-s[5])<.4*t&&l<w-1.5*t&&w-h-TickSize>=1.5*(h-l+2*TickSize);
 }
 protected override void OnBarUpdate(){
 if(Bars.IsFirstBarOfSession||CurrentBar==0){pv=vol=0;start=CurrentBar;baseP=P;count=losses=0;armed=0;}
 pv+=Volume[0]*(High[0]+Low[0]+Close[0])/3;vol+=Volume[0];if(vol<=0)return;v=pv/vol;
 if(CurrentBar<205||a[0]<=0)return;
 if(active){hi=Math.Max(hi,H(dir,0));lo=Math.Min(lo,L(dir,0));
 if(Position.MarketPosition==MarketPosition.Flat){double net=P-lastP;if(net<0)losses++;else losses=0;active=false;armed=0;
 if(Csv)System.IO.File.AppendAllText(path,string.Format(System.Globalization.CultureInfo.InvariantCulture,"{0},{1:yyyyMMdd HH:mm:ss},{2},{3},{4},{5},{6},{7},{8},{9}\n",bar,Time[0],id,dir,qty,entry,stop,net,hi-dir*entry,dir*entry-lo));return;}
 if(split&&Position.Quantity<=qty-Math.Min(TargetQty,qty)){double next=dir*f[0]-TickSize;if(BreakEven)next=Math.Max(next,dir*entry);if(next>trail){if(next>=C(dir,0)){if(dir>0)ExitLong("TrailExit","Run");else ExitShort("TrailExit","Run");}else{trail=next;SetStopLoss("Run",CalculationMode.Price,Instrument.MasterInstrument.RoundToTickSize(dir*trail),false);}}}return;}
 if(armed>0){if(High[0]>=entry&&dir>0||Low[0]<=entry&&dir<0){active=true;count++;hi=H(dir,0);lo=L(dir,0);armed=0;if(Position.MarketPosition==MarketPosition.Flat){active=false;if(P<lastP)losses++;else losses=0;if(Csv)System.IO.File.AppendAllText(path,string.Format(System.Globalization.CultureInfo.InvariantCulture,"{0},{1:yyyyMMdd HH:mm:ss},{2},{3},{4},{5},{6},{7},{8},{9}\n",bar,Time[0],id,dir,qty,entry,stop,P-lastP,hi-dir*entry,dir*entry-lo));}return;}if(--armed==0||L(dir,0)<=dir*stop){armed=0;return;}Submit();return;}
 if(Position.MarketPosition!=MarketPosition.Flat||CurrentBar-start<8||count>=MaxTrades||losses>=2||baseP-P>=DailyLoss||Bars.IsLastBarOfSession)return;
 for(int k=1;k<=8;k++)if((SetupMask&(1<<(k-1)))!=0)for(int d=1;d>=-1;d-=2){double bottom;if(!Signal(k,d,out bottom))continue;double e=H(d,0)+TickSize;double r=e-bottom+TickSize;if(r<.5*a[0]||r>1.5*a[0])continue;int n=TradeSize;if(RiskCap>0)n=Math.Min(n,(int)(RiskCap/(r*Instrument.MasterInstrument.PointValue)));if(n<1)continue;
 dir=d;id=k;qty=n;entry=d*e;stop=d*(bottom-TickSize);trail=d*stop;risk=r;split=Runner&&qty>TargetQty;lastP=P;bar=CurrentBar;armed=2;Submit();return;}
 }
 void Submit(){int q=split?TargetQty:qty;SetStopLoss("PT",CalculationMode.Price,stop,false);SetProfitTarget("PT",CalculationMode.Ticks,Math.Max(1,Math.Round(TargetR*risk/TickSize)));if(split)SetStopLoss("Run",CalculationMode.Price,stop,false);
 if(dir>0){EnterLongStopMarket(q,entry,"PT");if(split)EnterLongStopMarket(qty-q,entry,"Run");}else{EnterShortStopMarket(q,entry,"PT");if(split)EnterShortStopMarket(qty-q,entry,"Run");}}
 }
}