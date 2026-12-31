"""T7 of plan-bbe06b: drop each member that a shared maker sets, one at a time; which tests are red?"""
import json,re,subprocess,sys
src,part,of=sys.argv[1],int(sys.argv[2]),int(sys.argv[3])
D="src/Sharpy.Compiler/Semantic/"
MAKERS=[("function",D+"NameResolver.Members.cs","FunctionSymbol DeclaredFunction("),("field",D+"NameResolver.Members.cs","VariableSymbol DeclaredField("),
 ("enum",D+"NameResolver.cs","VariableSymbol EnumMemberField("),("parameter",D+"Symbol.cs","ParameterSymbol CreateFrom("),
 ("property",D+"Symbol.cs","PropertySymbol OfHalf("),("event",D+"Symbol.cs","EventSymbol OfHalf(")]
MIRROR={"function.Parameters","function.ReturnType","function.DeclarationSpan","field.Type","parameter.Type"}
def sh(*a): return subprocess.run(a,cwd=src,capture_output=True,text=True)
def rows():
    for k,f,sig in MAKERS:
        t=open(f"{src}/{f}").read(); i=t.index(sig)
        m=re.compile(r"(=> new\(\)|return new \w+Symbol)\s*\{\n(.*?)\n\s*\};",re.S).search(t,i)
        for l in re.finditer(r"^\s*(\w+) = .*$",m[2],re.M):
            if l[1] in("Name","Kind"): continue
            a=m.start(2)+l.start(); yield f"{k}.{l[1]}",f,t[:a]+t[a+len(l[0])+1:]
def test(flt):
    p=sh("dotnet","test","src/Sharpy.Compiler.Tests","--no-build","--filter",flt,"--logger","console;verbosity=normal")
    o=p.stdout+p.stderr; n=re.search(r"Total tests: (\d+)",o)
    return re.findall(r"^\s+Failed (\S.*?) \[",o,re.M),int(n[1]) if n else 0
def build():
    p=sh("dotnet","build","src/Sharpy.Compiler.Tests","--nologo","-v","q","-p:TreatWarningsAsErrors=false"); return p.returncode==0,(p.stdout+p.stderr)[-800:]
Q="FullyQualifiedName~.SymbolFactMirrorConformanceTests|FullyQualifiedName~.ModuleLoaderTests|FullyQualifiedName~.NameResolverTests"
W="(FullyQualifiedName~Compiler.Tests.Semantic|FullyQualifiedName~FileBasedIntegrationTests|FullyQualifiedName~Compiler.Tests.Services)&Category!=GapDiscovery"
bad=0; ok,log=build(); r,n=test(Q); print("CONTROL quick",n,"red",r,flush=True); bad+=bool(r) or not n or not ok
R=list(rows()); print("ROWS",len(R),flush=True)
if part==0: r,n=test(W); print("CONTROL wide",n,"red",r,flush=True); bad+=bool(r) or not n
for k,f,t in R[part::of]:
    p=f"{src}/{f}"; keep=open(p).read(); open(p,"w").write(t); ok,log=build()
    if not ok: print("FACT",k,"NOBUILD",log,flush=True); bad+=1
    else:
        r,n=test(Q); mir=[x for x in r if "SymbolFactMirror" in x]; oth=[x for x in r if x not in mir]; w=""
        if not oth: oth,nw=test(W); oth=[x for x in oth if "SymbolFactMirror" not in x]; w=f"wide {nw}"
        good=bool(mir)==(k in MIRROR); bad+=not good
        print("FACT",k,"ok" if good else "BAD","mirror",len(mir),"others",len(oth),w,json.dumps([x[:150] for x in oth[:4]]),"" if mir or oth else "NOTHING RED",flush=True)
    open(p,"w").write(keep)
print("DONE bad",bad); sys.exit(bad>0)
