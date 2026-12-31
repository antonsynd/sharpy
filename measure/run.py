#!/usr/bin/env python3
"""The measuring tool of slice 4. All work goes to --work; nothing is written to the repository.

 run.py build   KEY=<tree dir> ... [--configs Release,Debug] [--stdlib DIR]      build the tool against each tree
 run.py frames  KEY ... [--configs ..]        frame of every method, and the difference of each to the one before it and to the first
 run.py alloc   KEY ... [--take i/n] [--configs ..] [--occ]   bytes over the fixtures (and per construct), the same differences
 run.py depth   KEY KEY.. [--shapes REGEX] [--part i/n] [--k 600]   painted stack: bytes per level per phase, inferred depth at 2 MB
 run.py cli     KEY KEY.. --shapes a,b,c       the deepest nesting the real CLI takes on a 2 MB main thread (needs KEY's CLI: --cli)
 run.py time    KEY KEY   [--rounds 4] [--take i/n]   A B B A ... thread CPU time over the fixtures
The cli route 'analysis' is `emit diagnostics`, as the verification of slice 3 searched; '--route emit' is `emit csharp`.
The first KEY is the base."""
import sys,os,re,json,subprocess,collections,statistics,argparse,shutil,time
D=os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0,D); import frames as F
from concurrent.futures import ThreadPoolExecutor
PH=['start','parse','names','imports','inherit','check','emit','assembly']; SEM=[2,3,4,5]
ap=argparse.ArgumentParser(description=__doc__,formatter_class=argparse.RawDescriptionHelpFormatter)
ap.add_argument('cmd'); ap.add_argument('keys',nargs='*'); ap.add_argument('--work',default='work'); ap.add_argument('--configs',default='Release'); ap.add_argument('--stdlib'); ap.add_argument('--fixtures')
ap.add_argument('--take',default='0/1'); ap.add_argument('--part',default='0/1'); ap.add_argument('--occ',action='store_true'); ap.add_argument('--shapes',default='.'); ap.add_argument('--k',default='600')
ap.add_argument('--route',default='analysis'); ap.add_argument('-j',type=int,default=1); ap.add_argument('--rounds',type=int,default=4); ap.add_argument('--passes',default='1'); ap.add_argument('--dotnet',default='dotnet'); ap.add_argument('--full',action='store_true'); ap.add_argument('--limit',default='120'); ap.add_argument('--tol',type=float,default=0.01)
A=ap.parse_args(); W=os.path.abspath(A.work); os.makedirs(W,exist_ok=True); CF=A.configs.split(',')
ENV=dict(os.environ,DOTNET_TieredCompilation='0',DOTNET_EnableAVX512='0',DOTNET_EnableAVX512F='0',DOTNET_gcServer='0',DOTNET_gcConcurrent='0',DOTNET_GCgen0size='0x8000000',HOME=W+'/home',DOTNET_CLI_TELEMETRY_OPTOUT='1',DOTNET_NOLOGO='1')
os.makedirs(W+'/home',exist_ok=True)
T0=time.time()
def say(*a): print(*a,flush=True)
def out(k,c): return f'{W}/{k}.{c}'
def exe(k,c): return out(k,c)+'/Sharpy.Compiler.Benchmarks'
def sh(a,env=ENV,**kw): return subprocess.run(a,env=env,capture_output=True,text=True,errors='replace',**kw)
def par(jobs):
    with ThreadPoolExecutor(A.j) as x: return [f.result() for f in [x.submit(*j) for j in jobs]]
def note(title,lines):
    """a compact table to the log, and as one annotation"""
    say(f'### {title}'); [say(l) for l in lines]
    if os.environ.get('GITHUB_ACTIONS'):
        t='\n'.join(lines)[:3800]; say(f'::notice title=SXD-M {title}::'+t.replace('%','%25').replace('\r','').replace('\n','%0A'))
def raw(name,obj):
    """the numbers themselves, packed, for the reader of the log"""
    import base64,zlib
    b=base64.b64encode(zlib.compress(json.dumps(obj,separators=(',',':')).encode(),9)).decode()
    for i in range(0,len(b),8000): say(f'RAW {name} {i//8000} {b[i:i+8000]}')
def pct(a,b): return f'{(b-a)/a*100:+.2f}%' if a else 'n/a'
def pairs(ks):
    """each against the one before it, and each against the first; the second key is the commit before the first of the batch"""
    r=[]
    for i in range(1,len(ks)):
        if i>1: r.append((ks[i-1],ks[i],'parent'))
        r.append((ks[0],ks[i],'base'))
    return r

def build():
    for kv in A.keys:
        k,tree=kv.split('=',1); tree=os.path.abspath(tree)
        for c in CF:
            o=out(k,c); s=o+'.src'; os.makedirs(s,exist_ok=True)
            for f in os.listdir(D):
                if f.endswith(('.cs','.csproj')): shutil.copy(f'{D}/{f}',s)
            t=time.time(); p=subprocess.run([A.dotnet,'build',s+'/measure.csproj','-c',c,f'-p:Tree={tree}','-o',o,'--nologo','-v','q'],capture_output=True,text=True)
            if p.returncode: say(p.stdout[-4000:],p.stderr[-2000:]); sys.exit(f'build of {k} {c} failed')
            if A.stdlib:
                for f in os.listdir(A.stdlib):
                    if f.endswith('.dll') and not os.path.exists(f'{o}/{f}'): shutil.copy(f'{A.stdlib}/{f}',o)
            shutil.rmtree(s); say(f'built {k} {c} {time.time()-t:.0f}s')
def frames():
    # two states: every static constructor has run (as in a compiler at work), or none
    for c in CF:
        def graph(k):
            g=f'{out(k,c)}.graph'
            if not os.path.exists(g): t=sh([exe(k,c),'graph']).stdout; open(g,'w').write(t)
        def one(k,st):
            j=f'{out(k,c)}.{st}.jit'; r=f'{out(k,c)}.{st}.frames.json'
            if not os.path.exists(r):
                if os.path.exists(j): os.remove(j)
                p=sh([exe(k,c),'prepare']+(['--init'] if st=='init' else []),dict(ENV,DOTNET_JitDisasm='*',DOTNET_JitDisasmAssemblies='Sharpy.Compiler',DOTNET_JitDisasmDiffable='1',DOTNET_JitStdOutFile=j))
                if not p.stdout.startswith('prepared'): sys.exit(p.stdout[-800:]+p.stderr[-800:])
                with open(j,errors='replace') as f: isa=next((l.strip() for l in f if 'Emitting BLENDED' in l),'?')
                d=F.read(j,f'{out(k,c)}.graph'); json.dump(d,open(r,'w')); os.remove(j); say(k,c,st,p.stdout.split('\n')[0],isa,'listed',sum(map(len,d.values())),'recursive',sum(v[2] for x in d.values() for v in x))
            return json.load(open(r))
        par([(graph,k) for k in A.keys]); q=[(k,st) for k in A.keys for st in ('init','cold')]; J=dict(zip(q,par([(one,*z) for z in q])))
        for a,b,why in pairs(A.keys):
            R={}
            for st in ('init','cold'):
                for kind,rec,n,x,y in F.diff(J[a,st],J[b,st]): R.setdefault((n,kind),[rec,x,y,[]])[3].append(st)
            cnt=collections.Counter((kind,'rec' if v[0] else 'other') for (n,kind),v in R.items())
            L=[' '.join(f'{k}/{r}={n}' for (k,r),n in sorted(cnt.items())) or 'no frame differs']
            order={'larger':0,'new':1,'count':2,'gone':3,'smaller':4}
            for (n,kind),(rec,x,y,sts) in sorted(R.items(),key=lambda i:(order[i[0][1]],not i[1][0],i[0][0])):
                if not rec and not A.full and not(kind=='larger' and y[-1][0]>=x[-1][0]+64): continue
                L.append(f"{kind}{'*' if rec else ''} {F.short(n)[:140]} {fr(x)} -> {fr(y)}"+('' if len(sts)==2 else f' [{sts[0]} only]'))
            note(f'frames {c} {a} -> {b} ({why})',L)
def fr(v): return ','.join(str(m) if not f else f'{m}+{f}' for m,f in v) or '-'
def fixtures():
    r=os.path.abspath(A.fixtures); L=[]
    for root in (r+'/src/Sharpy.Compiler.Tests/Integration/TestFixtures',r+'/src/Sharpy.Stdlib.Tests/Integration/TestFixtures'):
        for d,ds,fs in os.walk(root):
            ds.sort()
            if d!=root and 'main.spy' in fs and not any(f[:-4]+e in fs for f in fs if f.endswith('.spy') and f!='main.spy' for e in ('.expected','.error')):
                ds.clear(); L.append((d+'/main.spy',feat(d+'/main'))); continue
            for f in sorted(fs):
                b=f[:-4]
                if f.endswith('.spy') and b+'.skip' not in fs and any(b+e in fs for e in ('.expected','.error','.warning')): L.append((d+'/'+f,feat(d+'/'+b)))
    p=W+'/fixtures.txt'; open(p,'w').write(''.join(f'{a}\t{b}\n' for a,b in L)); say(len(L),'fixtures'); return p
def feat(b):
    try: return ','.join(l.split('#')[0].strip() for l in open(b+'.features') if l.split('#')[0].strip())
    except OSError: return ''
def preload(env=ENV):
    so=D+'/shim.so'
    if not os.path.exists(so): subprocess.run(['gcc','-shared','-fPIC','-O1','-o',so,D+'/shim.c','-ldl'],check=True)
    return dict(env,LD_PRELOAD=so)
def load(p): 
    r={}
    for l in open(p):
        n,v,lo,hi,ns=l.rstrip('\n').split('\t'); r[n]=(v,*[[int(x) for x in y.split(',')] for y in (lo,hi,ns)])
    return r
def warmed(k,c,rows,env):
    """a home of its own for each tree, with the overload index of the referenced assemblies already on disk: the process that builds an index allocates otherwise than the one that reads it"""
    h=f'{out(k,c)}.home'; e=dict(env,HOME=h)
    if not os.path.isdir(h):
        os.makedirs(h); f=f'{out(k,c)}.warm'; open(f,'w').write('\n'.join((rows[:3]+[r for r in rows if '/interop/' in r or 'clr' in r])[:150])+'\n')
        p=sh([exe(k,c),'fixtures',f,f+'.out','--passes','1','--warm','0'],e)
        if p.returncode: sys.exit(p.stdout[-800:]+p.stderr[-1500:])
    return e
def alloc():
    ti,tn=map(int,A.take.split('/')); rows=open(fixtures()).read().splitlines()[ti::tn]; env=preload(); P=4   # always four processes, so that a figure does not depend on -j
    for i in range(P): open(f'{W}/part{i}.txt','w').write('\n'.join(rows[i::P])+'\n')
    def run(k,c,what,i):
        env=home[k]; r=f'{out(k,c)}.{what}{i}.txt'; t=time.time()
        if not os.path.exists(r):
            # one processor each: ArrayPool keeps its arrays per processor, and a thread that moves allocates anew
            cpu=['taskset','-c',str(sorted(os.sched_getaffinity(0))[(4 if what=='occ' else i)%os.cpu_count()])]
            p=sh(cpu+[exe(k,c),'occ',r] if what=='occ' else cpu+[exe(k,c),'fixtures',f'{W}/part{i}.txt',r,'--passes',A.passes,'--warm','1'],env)
            if p.returncode: sys.exit(p.stdout[-800:]+p.stderr[-1500:])
            say(k,c,what,i,f'{time.time()-t:.0f}s')
        return r
    for c in CF:
        home=dict(zip(A.keys,par([(warmed,k,c,rows,preload()) for k in A.keys])))
        q=[(k,'alloc',i) for k in A.keys for i in range(P)]+([(k,'occ',0) for k in A.keys] if A.occ else []); got=dict(zip(q,par([(run,k,c,w,i) for k,w,i in q])))
        R={k:{n:v for i in range(P) for n,v in load(got[k,'alloc',i]).items()} for k in A.keys}
        O={k:{l.split('\t')[0]:l.rstrip('\n').split('\t')[1:] for l in open(got[k,'occ',0])} for k in A.keys} if A.occ else {}
        ns=sorted(R[A.keys[0]]); raw(f'alloc.{c}',{'names':[n.split('TestFixtures/')[-1] for n in ns] if A.keys[0]=='base' else ns,**{k:[[sum(R[k][n][1][i] for i in SEM),sum(R[k][n][1])] for n in ns] for k in A.keys}}); raw(f'occ.{c}',O)
        for a,b,why in pairs(A.keys):
            x,y=R[a],R[b]; both=[n for n in x if n in y]; L=[]
            for lab,ph in [(PH[i],[i]) for i in range(8)]+[('semantic',SEM),('whole',range(8))]:
                s=[(sum(x[n][1][i] for i in ph),sum(y[n][1][i] for i in ph)) for n in both]; p,q=map(sum,zip(*s))
                up=sum(v>u+256 for u,v in s); dn=sum(v<u-256 for u,v in s); L.append(f'{lab:<9}{p:>16,} -> {q:>16,} {q-p:>+13,} {pct(p,q):>8}  up {up} down {dn} (by more than 256 bytes) of {len(s)}')
            bad=[n for n in both if x[n][0]!=y[n][0]]; L.append(f'fixtures {len(both)}, another verdict {len(bad)} {bad[:3]}')
            w=sorted(((sum(y[n][1][i]-x[n][1][i] for i in SEM),n) for n in both),reverse=True); short=lambda n:n.split('TestFixtures/')[-1]
            L+=[f'  {d:+,} {short(n)}' for d,n in w[:6] if d>0]
            if A.occ:
                o,q=O[a],O[b]; rows=[]
                for n in o:
                    if n in q:
                        u,v=[[float(z) for z in s[1].split(',')] for s in (o[n],q[n])]; d=sum(v[i]-u[i] for i in SEM)
                        if o[n][0]!=q[n][0]: L.append(f'occ {n}: verdict {o[n][0]} -> {q[n][0]}')
                        if abs(d)>=40: rows.append((d,n,sum(u[i] for i in SEM),sum(v[i] for i in SEM)))
                rows.sort(reverse=True); L.append(f'constructs {len(o)}: {sum(r[0]>0 for r in rows)} up, {sum(r[0]<0 for r in rows)} down by 40 bytes or more per occurrence'); L+=[f'  occ {n} {u:,.0f} -> {v:,.0f} ({d:+.1f})' for d,n,u,v in rows if d>0][:25]+[f'  occ {n} {u:,.0f} -> {v:,.0f} ({d:+.1f})' for d,n,u,v in rows if d<0][-10:]
            note(f'alloc {c} {a} -> {b} ({why})',L)
def depth():
    i,n=map(int,A.part.split('/'))
    def run(k,c,q):
        names=[s for s in sh([exe(k,c),'shapes','--k',A.k]).stdout.split() if re.search(A.shapes,s)][i::n][q::A.j]; f=f'{W}/{k}.{c}.{i}.{q}.shapes'; open(f,'w').write('\n'.join(names)); at=0; R={}
        while at<len(names):
            p=sh([exe(k,c),'depth',f,'--root',f'{W}/{k}.{c}.{i}.{q}.p','--skip',str(at),'--limit',A.limit]); last=None
            for l in p.stdout.split('\n'):
                x=l.split('\t')
                if x[0]=='BEGIN': last=x[1]
                elif x[0]=='DEPTH': R[x[1]]=(x[2],x[3],int(x[4]),int(x[5]),[[int(z) for z in y.split(',')] for y in x[6:14]]); last=None
                elif x[0] in('THROWN','TIMEOUT'): R[x[1]]=x[0]+' '+' '.join(x[2:]); last=None
            if last: R[last]=f'CRASH {p.returncode} '+p.stderr[:80].replace('\n',' ')
            at=max([names.index(z)+1 for z in R],default=len(names)) if p.returncode else len(names)
        return R
    for c in CF:
        q=[(k,p) for k in A.keys for p in range(A.j)]; t=time.time(); got=dict(zip(q,par([(run,k,c,p) for k,p in q])))
        R={k:{a:b for p in range(A.j) for a,b in got[k,p].items()} for k in A.keys}; say(c,len(R[A.keys[0]]),f'shapes {time.time()-t:.0f}s')
        for k in R: json.dump(R[k],open(f'{out(k,c)}.{i}.depth.json','w'))
        raw(f'depth.{c}.{i}',R); table(c,R)
STACK=2<<20
def fit(r):
    """per phase (bytes per level, bytes at level 0); the level at which 2 MB are used, with its phase: of the analysis, and with the emitter"""
    v1,v2,n1,n2,d=r; P=[((b-a)/(n2-n1),a-(b-a)/(n2-n1)*n1) for a,b in d]; L=[((STACK-65536-c)/s if c<STACK-65536 else 0,i) for i,(s,c) in enumerate(P) if s>12]
    return P,min((x for x in L if x[1]<6),default=(float('inf'),0)),min(L,default=(float('inf'),0))
def table(c,R,sub=False):
    """A loss: the inferred depth falls by more than the tolerance, and the phase that sets it is at the larger number at least 600 bytes deeper
    (the leaf of a recursion moves by up to 500). 'deeper': a phase takes more, and another one still overflows first."""
    ks=list(R); a=ks[0]
    if len(ks)>2 and not sub:
        for i in range(2,len(ks)): table(c,{ks[i-1]:R[ks[i-1]],ks[i]:R[ks[i]]},True)
    if A.full or len(ks)==1:
        for n,r in R[a].items():
            if isinstance(r,str): say(f'{n:<34} {r}'); continue
            P,(l,p),(m,q)=fit(r); say(f'{n:<34} {r[0]:<16} analysis {l:>7.0f} {PH[p]:<8} whole {m:>7.0f} {PH[q]:<8}'+' '.join(f'{PH[i]}={s:.0f}/{c0/1024:.0f}K' for i,(s,c0) in enumerate(P) if s>12 or c0>30000))
    for b in ks[1:]:
        L=[]; loss=[]; ch=[]; lim=[]
        for n in R[a]:
            x,y=R[a][n],R[b].get(n)
            if isinstance(x,str) or isinstance(y,str) or y is None:
                if x!=y: L.append(f'{n}: {x if isinstance(x,str) else x[0]} -> {y if isinstance(y,str) else y and y[0]}')
                continue
            if x[:2]!=y[:2]: L.append(f'{n}: verdict {x[:2]} -> {y[:2]}')
            P,*X=fit(x); Q,*Y=fit(y); lost=False
            # the parser refuses these beyond 120 levels (SPY0119): no depth to infer, only the bytes used
            if x[3]<=80 and re.search('^chain/|@',n): X=Y=[(0,0)]*2
            for lab,(lx,px),(ly,py) in zip(('analysis','whole'),X,Y):
                if lx in(0,float('inf')) or ly==float('inf'): continue
                z=ly/lx-1; lim.append(z)
                if z<-A.tol and y[4][py][1]>x[4][py][1]+600 and not(lab=='whole' and py<6): loss.append((z,f'LOSS {n}: {lab} {lx:.0f} -> {ly:.0f} ({z*100:+.1f}%), {PH[py]} {P[py][0]:.0f} -> {Q[py][0]:.0f} B/level, at 0 {P[py][1]:,.0f} -> {Q[py][1]:,.0f}')); lost=True
            g=[f'{PH[i]} {P[i][0]:.0f}->{Q[i][0]:.0f} B/level, at {x[3]} {u[1]:,}->{v[1]:,}' for i,(u,v) in enumerate(zip(x[4],y[4])) if v[1]>u[1]*(1+A.tol)+600]
            if g and not lost: ch.append('deeper '+n+(f' ({X[0][0]:.0f}->{Y[0][0]:.0f} {PH[Y[0][1]]}): ' if X[0][0] else ' (at most 120 levels): ')+'; '.join(g))
        loss.sort(); refused=sum(1 for r in R[a].values() if isinstance(r,str) or r[0].startswith('refused'))
        head=f'{len(R[a])} shapes ({refused} refused or without an answer), {len(loss)} losses over {A.tol*100:g}%; {sum(z>A.tol for z in lim)} depths grow; {len(ch)} deeper in some phase without a loss; change of the depth {min(lim,default=0)*100:+.2f}% .. {max(lim,default=0)*100:+.2f}%'
        note(f'depth {c} {a} -> {b} part {A.part} ({"parent" if sub else "base"})',[head]+L[:20]+[z for _,z in loss]+ch)
def cli():
    """KEY=<path of sharpyc>; the shapes are written by the first key's tool"""
    ks=[k.split('=',1) for k in A.keys]; tool=exe(ks[0][0],CF[0]); L=[]; hung=[]
    def ok(c,s,n):
        d=f'{W}/cli.{os.getpid()}'; shutil.rmtree(d,ignore_errors=True); sh([tool,'shape',s,str(n),d])
        e=dict(ENV) if not A.full else {k:v for k,v in ENV.items() if k!='DOTNET_TieredCompilation'}
        for again in(0,1):
            try: p=subprocess.run(['bash','-c','ulimit -c 0; ulimit -s 2048; exec "$0" "$@"',c,'emit']+(['diagnostics',d+'/main.spy'] if A.route=='analysis' else ['csharp',d+'/main.spy','-o',d+'/o.cs']),env=e,capture_output=True,text=True,errors='replace',timeout=240); break
            except subprocess.TimeoutExpired: say(f'NO-ANSWER {c.split("/t/")[-1].split("/")[0]} {s} {n} attempt {again+1} after 240 s')
        else: hung.append(f'{s}@{n}'); return False   # an overflowing compiler can hang instead of ending with 134
        if p.returncode in(134,139,-6,-11): return False
        return True
    for s in A.shapes.split(','):
        r=[]
        for k,c in ks:
            lo,hi=0,256
            while hi<60000 and ok(c,s,hi): lo,hi=hi,hi*2
            while hi-lo>max(2,lo*0.003): m=(lo+hi)//2; lo,hi=(m,hi) if ok(c,s,m) else (lo,m)
            r.append(lo); say(k,s,lo,f'{time.time()-T0:.0f}s')
        if hung: L.append('no answer twice, counted as refused: '+', '.join(hung)); hung.clear()
        L.append(f'{s}: '+' -> '.join(map(str,r))+f' ({pct(r[0],r[-1])})')
    note(f'cli {A.route} {" -> ".join(k for k,_ in ks)} 2 MB, optimised'+(' tiered' if A.full else ''),L)
def times():
    lst=fixtures(); env=preload(); c=CF[0]; ks=A.keys; runs=collections.defaultdict(list); order=[]
    rows=open(lst).read().splitlines(); home={k:warmed(k,c,rows,env) for k in ks}
    for r in range(A.rounds): order+=ks if r%2==0 else ks[::-1]
    for j,k in enumerate(order):
        o=f'{W}/time.{j}.txt'; p=sh(['taskset','-c',str(os.cpu_count()-1),exe(k,c),'fixtures',lst,o,'--take',A.take,'--passes',A.passes,'--warm','1'],home[k]); runs[k].append(load(o))
        if p.returncode: sys.exit(p.stderr[-800:])
    def tot(d,ph): return sum(sum(v[3][i] for i in ph) for v in d.values())/1e6
    L=[]
    for lab,ph in [(PH[i],[i]) for i in SEM]+[('semantic',SEM),('whole',range(8))]:
        m={k:[tot(d,ph) for d in runs[k]] for k in ks}; base=statistics.median(m[ks[0]]); L.append(f'{lab:<9}'+'  '.join(f'{k} {statistics.median(v):,.0f} ms ({pct(base,statistics.median(v))}) [{min(v):,.0f}..{max(v):,.0f}]' for k,v in m.items()))
    x=[]
    for k in ks[1:]:
        for n in runs[ks[0]][0]: u,v=[statistics.median(sum(d[n][3][i] for i in SEM) for d in runs[z]) for z in (ks[0],k)]; x+=[v/u-1] if u else []
        L.append(f'{k}: median over the fixtures of the change of the semantic time {statistics.median(x)*100:+.2f}%'); x=[]
    note(f'time {c} {" ".join(ks)}: thread CPU, {A.rounds} rounds',L)
{'build':build,'frames':frames,'alloc':alloc,'depth':depth,'cli':cli,'time':times}[A.cmd]()
