using System.Runtime.CompilerServices; using Sharpy.Compiler; using Sharpy.Compiler.Logging; using Sharpy.Compiler.Shared;
public static unsafe class Probe {
  [ThreadStatic] static byte* Lo; [ThreadStatic] static byte* Hi;
  [MethodImpl(MethodImplOptions.NoInlining|MethodImplOptions.NoOptimization)] static void Paint(){ byte x; byte* sp=&x-4096; Hi=sp; new Span<byte>(Lo,(int)(sp-Lo)).Fill(0xA7); }
  [MethodImpl(MethodImplOptions.NoInlining|MethodImplOptions.NoOptimization)] static long Used(){ var s=new ReadOnlySpan<ulong>(Lo,(int)((Hi-Lo)/8)); int i=s.IndexOfAnyExcept(0xA7A7A7A7A7A7A7A7UL); return i<0?0:Hi-Lo-8L*i; }
  // phases: 0 before the checker, 1 checker, 2 validation and the rest of CheckModule, 3 after
  sealed class Lg:ICompilerLogger{ public bool stack; public int ph; public long[] v=new long[4]; long mark; public int checks;
    public void Start(){ ph=0; if(stack) Paint(); else mark=GC.GetAllocatedBytesForCurrentThread(); }
    [MethodImpl(MethodImplOptions.NoInlining)] public void To(int n){ if(stack){ long u=Used(); if(u>v[ph]) v[ph]=u; Paint(); } else { long t=GC.GetAllocatedBytesForCurrentThread(); v[ph]+=t-mark; mark=GC.GetAllocatedBytesForCurrentThread(); } ph=n; }
    public void LogTokenRead(string a,int b,int c,string d){} public void LogIndentChange(int a,int b){} public void LogParseEnter(string a,int b){} public void LogParseExit(string a,bool b){} public void LogError(string a,int b,int c){} public void LogWarning(string a,int b,int c){} public void LogDebug(string a){} public void LogTrace(string a){} public void LogMetrics(string a){} public bool IsEnabled(CompilerLogLevel l)=>l<=CompilerLogLevel.Info;
    public void LogInfo(string m){ if(m=="Starting type checking"){ checks++; To(1);} else if(m.StartsWith("Starting validation pipeline",StringComparison.Ordinal)) To(2); else if(m.StartsWith("Completed type checking",StringComparison.Ordinal)) To(3); } }
  static void Run(string s,string path,string[] feats,long[] o,bool stack,bool compile,string[] first){
    var f=FeatureFlags.None; if(feats.Length>0) f=f.Enable(feats);
    var refs=new[]{Path.Combine(AppContext.BaseDirectory,"Sharpy.Stdlib.dll")};
    var opt=CompilerOptionsFactory.ForCli(features:f,references:refs); var lg=new Lg{stack=stack};
    long a=GC.GetAllocatedBytesForCurrentThread(); lg.Start();
    try{ var c=new Compiler(opt,lg); var r=compile?c.Compile(s,path):c.Analyze(s,path); lg.To(0);
      o[4]=stack?0:GC.GetAllocatedBytesForCurrentThread()-a; o[5]=r.Success?1:0; var all=r.Diagnostics.GetAll(); o[6]=all.Count; first[0]=r.Success?"":all.Where(d=>d.IsError).Select(d=>d.ToString()).FirstOrDefault(); }
    catch(Exception e){ lg.To(0); o[5]=-1; first[0]=e.GetType().Name+" "+e.Message; }
    for(int i=0;i<4;i++) o[i]=lg.v[i]; o[7]=lg.checks; }
  public static void Alloc(string s,string p,string[] f,long[] o,bool compile,string[] first)=>Run(s,p,f,o,false,compile,first);
  public static void Stack(string s,string p,string[] f,long[] o,bool compile,string[] first,long size){ byte x; Lo=(byte*)(((ulong)&x-(ulong)size+262144UL)&~15UL); Run(s,p,f,o,true,compile,first); }
}
