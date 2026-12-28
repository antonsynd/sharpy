using System.Reflection; using System.Reflection.Emit; using System.Runtime.CompilerServices; using System.Runtime.Loader; using System.Text;
delegate void AllocF(string s,string p,string[] f,long[] o,bool compile,string[] first); delegate void StackF(string s,string p,string[] f,long[] o,bool compile,string[] first,long size);
static class H {
  // The per-thread generator of object hash codes: found by its behaviour, set before each run, so that every variant sees the same codes.
  static unsafe uint* Seed(){ var ip=(IntPtr)typeof(Thread).GetField("_DONT_USE_InternalThread",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(Thread.CurrentThread); var p=(uint*)ip; 
    var cand=new List<int>(); for(int i=0;i<1024;i++){ cand.Add(i); } for(int r=0;r<4;r++){ uint h=(uint)RuntimeHelpers.GetHashCode(new object()); cand=cand.Where(i=>(p[i]>>6)==h).ToList(); } if(cand.Count!=1) throw new Exception("seed not found: "+cand.Count); return p+cand[0]; }

  static (Assembly comp,Assembly probe) Load(string dir){ var alc=new AssemblyLoadContext(Path.GetFileName(dir)); var b=AppContext.BaseDirectory;
    var c=alc.LoadFromAssemblyPath(Path.GetFullPath(dir)+"/Sharpy.Compiler.dll"); var p=alc.LoadFromAssemblyPath(b+"/Probe.dll"); return (c,p); }
  static string[] Feats(string f){ var d=Path.GetDirectoryName(f); var n=Path.GetFileName(f)=="main.spy"&&File.Exists(d+"/main.features")?d+"/main.features":Path.ChangeExtension(f,".features"); return File.Exists(n)?File.ReadAllLines(n).Select(l=>l.Trim()).Where(l=>l!=""&&l[0]!='#').ToArray():Array.Empty<string>(); }
  static unsafe int Main(string[] a){ // Host mode variantDirs(,) args
    if(a[0]=="prep") return Prep(a[1],a[2]); System.Diagnostics.Trace.Listeners.Clear();
    // alloc|stack dirs listfile reps out [compile]
    var vs=a[1].Split(',').Select(d=>(name:Path.GetFileName(d),l:Load(d))).ToArray(); var files=File.ReadAllLines(a[2]).Where(l=>l!="").ToArray(); int reps=int.Parse(a[3]); bool compile=a.Contains("compile"), det=a.Contains("detail"); bool stack=a[0]=="stack"; long size=(a.Contains("big")?512L:96L)<<20;
    using var w=new StreamWriter(a[4]); int done=0;
    var al=vs.Select(v=>v.l.probe.GetType("Probe").GetMethod("Alloc").CreateDelegate<AllocF>()).ToArray(); var st=vs.Select(v=>v.l.probe.GetType("Probe").GetMethod("Stack").CreateDelegate<StackF>()).ToArray();
    Console.WriteLine($"runtime {Environment.Version} jitopt "+string.Join(" ",vs.Select(v=>v.name+"="+!(v.l.comp.GetCustomAttribute<System.Diagnostics.DebuggableAttribute>()?.IsJITOptimizerDisabled??false))));
    var t=new Thread(()=>{ var seed=Seed(); foreach(var f in files){ string s; try{s=File.ReadAllText(f);}catch{continue;} var fe=Feats(f); var res=vs.Select(_=>new List<long[]>()).ToArray(); var err=vs.Select(_=>new string[1]).ToArray();
        for(int r=0;r<reps;r++) for(int i=0;i<vs.Length;i++){ var o=new long[8]; *seed=(uint)(12345+r*7919); if(stack) st[i](s,f,fe,o,compile,err[i],size); else al[i](s,f,fe,o,compile,err[i]); if(r>0||reps==1) res[i].Add(o); }
        for(int i=0;i<vs.Length;i++){ long[] pick=new long[8]; for(int k=0;k<8;k++){ var z=res[i].Select(o=>o[k]).OrderBy(x=>x).ToArray(); pick[k]=z[0]; }
          w.WriteLine($"{f}\t{vs[i].name}\t{string.Join('\t',pick)}\t{err[i][0]?.Replace('\n',' ').Replace('\t',' ')}"+(det?"\t"+string.Join(' ',res[i].Select(o=>o[1])):"")); }
        if(++done%200==0){ w.Flush(); Console.WriteLine($"{done}/{files.Length} {DateTime.Now:T}"); } } }, stack?(int)size:256<<20); t.Start(); t.Join(); return 0; }

  // ---- IL: calls, allocations; then PrepareMethod
  const BindingFlags All=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static|BindingFlags.DeclaredOnly;
  static readonly OpCode[] One=new OpCode[256],Two=new OpCode[256];
  static string TN(Type t)=>t==null?"?":t.IsGenericParameter?t.Name:t.IsArray?TN(t.GetElementType())+"[]":t.IsByRef?TN(t.GetElementType())+"&":(t.DeclaringType!=null?TN(t.DeclaringType)+"+":"")+t.Name.Split('`')[0]+(t.IsGenericType?"<"+string.Join(",",t.GetGenericArguments().Select(TN))+">":"");
  static string MN(MethodBase m)=>TN(m.DeclaringType)+"."+m.Name;
  static string FN(Type t)=>(t.DeclaringType!=null?FN(t.DeclaringType)+"+":t.Namespace+".")+t.Name.Split((char)96)[0];
  static string Key(MethodBase m)=>FN(m.DeclaringType)+":"+m.Name+"/"+m.GetParameters().Length;
  static MethodBase Def(MethodBase m){ try{ if(m is MethodInfo mi&&mi.IsGenericMethod&&!mi.IsGenericMethodDefinition) m=mi.GetGenericMethodDefinition(); if(m.DeclaringType is {IsConstructedGenericType:true}) m=(MethodBase)m.Module.ResolveMethod(m.MetadataToken); }catch{} return m; }
  static readonly HashSet<Type> cc=new(); static void CC(Type t){ if(t!=null&&!t.ContainsGenericParameters&&!t.IsByRef&&!t.IsPointer) cc.Add(t); }
  static int Prep(string dir,string outp){ foreach(var f in typeof(OpCodes).GetFields()) if(f.GetValue(null) is OpCode o){ if(o.Size==1) One[(byte)o.Value]=o; else Two[(byte)o.Value]=o; }
    var asm=Load(dir).comp; var ms=asm.GetTypes().SelectMany(t=>t.GetMethods(All).Cast<MethodBase>().Concat(t.GetConstructors(All))).Where(m=>!m.IsAbstract).ToList();
    using var w=new StreamWriter(outp);
    var ov=new Dictionary<MethodBase,HashSet<MethodBase>>(); void OV(MethodBase b,MethodBase i){ b=Def(b); if(!ov.TryGetValue(b,out var h)) ov[b]=h=new(); h.Add(Def(i)); }
    foreach(var t in asm.GetTypes()){ foreach(var m in t.GetMethods(All)) if(m.IsVirtual&&!m.IsAbstract){ var b=m.GetBaseDefinition(); if(b!=m) OV(b,m); }
      if(!t.IsInterface) foreach(var it in t.GetInterfaces()) if(it.Assembly==asm&&!it.ContainsGenericParameters) try{ var map=t.GetInterfaceMap(it); for(int i=0;i<map.InterfaceMethods.Length;i++) if(map.TargetMethods[i]!=null) OV(map.InterfaceMethods[i],map.TargetMethods[i]); }catch{} }
    foreach(var m in ms){ var body=m.GetMethodBody(); if(body==null) continue; var il=body.GetILAsByteArray(); var mod=m.Module; Type[] ga=m.DeclaringType.IsGenericType?m.DeclaringType.GetGenericArguments():null, gm=m is MethodInfo mi&&mi.IsGenericMethod?mi.GetGenericArguments():null;
      foreach(var lv in body.LocalVariables) CC(lv.LocalType); var calls=new HashSet<string>(); var al=new List<string>(); int p=0;
      while(p<il.Length){ OpCode o=il[p]==0xFE?Two[il[++p]]:One[il[p]]; p++; int tok=0; switch(o.OperandType){ case OperandType.InlineNone: break; case OperandType.ShortInlineBrTarget: case OperandType.ShortInlineI: case OperandType.ShortInlineVar: p++; break; case OperandType.InlineVar: p+=2; break; case OperandType.InlineI8: case OperandType.InlineR: p+=8; break; case OperandType.InlineSwitch: p+=4+4*BitConverter.ToInt32(il,p); break; default: tok=BitConverter.ToInt32(il,p); p+=4; break; }
        if(o.OperandType==OperandType.InlineField) try{ CC(mod.ResolveField(tok,ga,gm).DeclaringType);}catch{} if(o.OperandType==OperandType.InlineTok||o.OperandType==OperandType.InlineType) try{ CC(mod.ResolveType(tok,ga,gm)); }catch{}
        if(o==OpCodes.Newarr){ al.Add("newarr "+TN(mod.ResolveType(tok,ga,gm))); } else if(o==OpCodes.Box){ var t=mod.ResolveType(tok,ga,gm); al.Add("box "+TN(t)); }
        else if(o.OperandType==OperandType.InlineMethod||(o==OpCodes.Ldtoken&&false)){ MethodBase c; try{ c=mod.ResolveMethod(tok,ga,gm);}catch{continue;} CC(c.DeclaringType); if(c is MethodInfo cm) CC(cm.ReturnType); var d=Def(c);
          if(c.DeclaringType?.Assembly==asm){ calls.Add((o==OpCodes.Ldftn||o==OpCodes.Ldvirtftn?"&":"")+Key(d)); if(o==OpCodes.Callvirt||o==OpCodes.Ldvirtftn) if(ov.TryGetValue(d,out var h)) foreach(var q in h) calls.Add(Key(q)); }
          else if(o!=OpCodes.Newobj) { bool vt=c is MethodInfo r&&(r.ReturnType==typeof(void)||r.ReturnType.IsPrimitive); if(!vt||c.DeclaringType==typeof(Enumerable)) al.Add("call "+MN(c)); else if(c.DeclaringType==typeof(Enumerable)) al.Add("call "+MN(c)); }
          if(o==OpCodes.Newobj&&!c.DeclaringType.IsValueType) al.Add("newobj "+TN(c.DeclaringType)); } }
      w.WriteLine($"M\t{Key(m)}\t{il.Length}\t{string.Join(';',calls)}\t{string.Join(';',al)}"); }
    w.Flush(); int bad=0; foreach(var t in asm.GetTypes()) CC(t); foreach(var t in cc) try{ RuntimeHelpers.RunClassConstructor(t.TypeHandle); }catch{}
    foreach(var m in ms){ try{ RuntimeTypeHandle[] inst=null; var args=(m.DeclaringType.IsGenericType?m.DeclaringType.GetGenericArguments():Type.EmptyTypes).Concat(m.IsGenericMethod?m.GetGenericArguments():Type.EmptyTypes).ToArray();
        if(args.Length>0) inst=args.Select(g=>{ var c=g.GetGenericParameterConstraints().FirstOrDefault(x=>x!=typeof(ValueType)); var vt=(g.GenericParameterAttributes&GenericParameterAttributes.NotNullableValueTypeConstraint)!=0; return (vt?typeof(int):c!=null&&!c.ContainsGenericParameters?c:typeof(object)).TypeHandle; }).ToArray();
        if(inst==null) RuntimeHelpers.PrepareMethod(m.MethodHandle); else RuntimeHelpers.PrepareMethod(m.MethodHandle,inst); }catch(Exception e){ bad++; w.WriteLine($"X\t{Key(m)}\t{e.GetType().Name}"); } }
    Console.WriteLine($"{dir}: {ms.Count} methods, {bad} not prepared"); return 0; }
}
