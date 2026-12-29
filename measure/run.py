#!/usr/bin/env python3
"""The measuring tool of slice 4. All work goes to --work; nothing is written to the repository.

 run.py build   KEY=<tree dir> ... [--configs Release,Debug] [--stdlib DIR]      build the tool against each tree
 run.py frames  KEY ... [--configs ..]        frame of every method, and the difference of each to the one before it and to the first
 run.py alloc   KEY ... [--take i/n] [--configs ..] [--occ]   bytes over the fixtures (and per construct), the same differences
 run.py depth   KEY KEY.. [--shapes REGEX] [--part i/n] [--k 600]   painted stack: bytes per level per phase, inferred depth at 2 MB
 run.py cli     KEY KEY.. --shapes a,b,c       the deepest nesting the real CLI takes on a 2 MB main thread (needs KEY's CLI: --cli)
 run.py time    KEY KEY   [--rounds 4] [--take i/n]   A B B A ... thread CPU time over the fixtures
KEYs that begin with '=' only (A=..., in the order given) are compared with the first one, which is the base."""
import sys,os,re,json,subprocess,collections,statistics,argparse,shutil,time
D=os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0,D); import frames as F
PH=['start','parse','names','imports','inherit','check','emit','assembly']; SEM=[2,3,4,5]
ap=argparse.ArgumentParser(description=__doc__,formatter_class=argparse.RawDescriptionHelpFormatter)
ap.add_argument('cmd'); ap.add_argument('keys',nargs='*'); ap.add_argument('--work',default='work'); ap.add_argument('--configs',default='Release'); ap.add_argument('--stdlib'); ap.add_argument('--fixtures')
ap.add_argument('--take',default='0/1'); ap.add_argument('--part',default='0/1'); ap.add_argument('--occ',action='store_true'); ap.add_argument('--shapes',default='.'); ap.add_argument('--k',default='600')
ap.add_argument('--rounds',type=int,default=4); ap.add_argument('--passes',default='1'); ap.add_argument('--dotnet',default='dotnet'); ap.add_argument('--full',action='store_true'); ap.add_argument('--limit',default='120'); ap.add_argument('--tol',type=float,default=0.01)
A=ap.parse_args(); W=os.path.abspath(A.work); os.makedirs(W,exist_ok=True); CF=A.configs.split(',')
ENV=dict(os.environ,DOTNET_TieredCompilation='0',DOTNET_EnableAVX512='0',DOTNET_EnableAVX512F='0',DOTNET_gcServer='0',DOTNET_gcConcurrent='0',DOTNET_GCgen0size='0x8000000',HOME=W+'/home',DOTNET_CLI_TELEMETRY_OPTOUT='1',DOTNET_NOLOGO='1')
os.makedirs(W+'/home',exist_ok=True)
T0=time.time()
def say(*a): print(*a,flush=True)
def out(k,c): return f'{W}/{k}.{c}'
def exe(k,c): return out(k,c)+'/Sharpy.Compiler.Benchmarks'
def sh(a,env=ENV,**kw): return subprocess.run(a,env=env,capture_output=True,text=True,errors='replace',**kw)
NOTES=[]
def note(title,lines):
    """a compact table to the log, and as one annotation"""
    say(f'### {title}'); [say(l) for l in lines]
    if os.environ.get('GITHUB_ACTIONS'):
        t='\n'.join(lines)[:3800]; say(f'::notice title=SXD-M {title}::'+t.replace('%','%25').replace('\r','').replace('\n','%0A'))
def pct(a,b): return f'{(b-a)/a*100:+.2f}%' if a else 'n/a'
def pairs(ks): return [(ks[i-1],ks[i],'parent') for i in range(1,len(ks))]+([(ks[0],ks[-1],'base')] if len(ks)>2 else [])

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
        J={}
        for k in A.keys:
            for st in ('init','cold'):
                j=f'{out(k,c)}.{st}.jit'; g=f'{out(k,c)}.graph'; r=f'{out(k,c)}.{st}.frames.json'
                if not os.path.exists(r):
                    if os.path.exists(j): os.remove(j)
                    p=sh([exe(k,c),'prepare']+(['--init'] if st=='init' else []),dict(ENV,DOTNET_JitDisasm='*',DOTNET_JitDisasmAssemblies='Sharpy.Compiler',DOTNET_JitDisasmDiffable='1',DOTNET_JitStdOutFile=j))
                    if not p.stdout.startswith('prepared'): sys.exit(p.stdout[-800:]+p.stderr[-800:])
                    if not os.path.exists(g): open(g,'w').write(sh([exe(k,c),'graph']).stdout)
                    with open(j,errors='replace') as f: isa=next((l.strip() for l in f if 'Emitting BLENDED' in l),'?')
                    d=F.read(j,g); json.dump(d,open(r,'w')); os.remove(j); say(k,c,st,p.stdout.split('\n')[0],isa,'listed',sum(map(len,d.values())),'recursive',sum(v[2] for x in d.values() for v in x))
                J[k,st]=json.load(open(r))
        for a,b,why in pairs(A.keys):
            R={}
            for st in ('init','cold'):
                for kind,rec,n,x,y in F.diff(J[a,st],J[b,st]): R.setdefault((n,kind),[rec,x,y,[]])[3].append(st)
            cnt=collections.Counter((kind,'rec' if v[0] else 'other') for (n,kind),v in R.items())
            L=[' '.join(f'{k}/{r}={n}' for (k,r),n in sorted(cnt.items())) or 'no frame differs']
            order={'larger':0,'new':1,'count':2,'gone':3,'smaller':4}
            for (n,kind),(rec,x,y,sts) in sorted(R.items(),key=lambda i:(order[i[0][1]],not i[1][0],i[0][0])):
                if not rec and not A.full: continue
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
def alloc():
    lst=fixtures(); env=preload()
    for c in CF:
        R={}; O={}
        for k in A.keys:
            t=time.time(); r=f'{out(k,c)}.alloc.txt'
            if not os.path.exists(r):
                p=sh([exe(k,c),'fixtures',lst,r,'--take',A.take,'--passes',A.passes,'--warm','1'],env)
                if p.returncode: sys.exit(p.stdout[-800:]+p.stderr[-1500:])
                say(k,c,f'{time.time()-t:.0f}s',p.stdout.strip().split('\n')[-1])
            R[k]=load(r)
            if A.occ:
                o=f'{out(k,c)}.occ.txt'
                if not os.path.exists(o):
                    p=sh([exe(k,c),'occ',o],env); 
                    if p.returncode: sys.exit(p.stderr[-1500:])
                O[k]={l.split('\t')[0]:l.rstrip('\n').split('\t')[1:] for l in open(o)}
        for a,b,why in pairs(A.keys):
            x,y=R[a],R[b]; both=[n for n in x if n in y]; L=[]
            for lab,ph in [(PH[i],[i]) for i in SEM]+[('semantic',SEM),('whole',range(8))]:
                s=[(sum(x[n][1][i] for i in ph),sum(y[n][1][i] for i in ph)) for n in both]; p,q=map(sum,zip(*s))
                up=sum(v>u for u,v in s); dn=sum(v<u for u,v in s); L.append(f'{lab:<9}{p:>16,} -> {q:>16,} {q-p:>+13,} {pct(p,q):>8}  up {up} down {dn} same {len(s)-up-dn}')
            bad=[n for n in both if x[n][0]!=y[n][0]]; L.append(f'fixtures {len(both)}, another verdict {len(bad)} {bad[:3]}')
            w=sorted(((sum(y[n][1][i]-x[n][1][i] for i in SEM),n) for n in both),reverse=True); short=lambda n:n.split('TestFixtures/')[-1]
            L+=[f'  {d:+,} {short(n)}' for d,n in w[:6] if d>0]
            if A.occ:
                o,q=O[a],O[b]; rows=[]
                for n in o:
                    if n in q:
                        u,v=[[float(z) for z in s[1].split(',')] for s in (o[n],q[n])]; d=sum(v[i]-u[i] for i in SEM)
                        if o[n][0]!=q[n][0]: L.append(f'occ {n}: verdict {o[n][0]} -> {q[n][0]}')
                        if abs(d)>=4: rows.append((d,n,sum(u[i] for i in SEM),sum(v[i] for i in SEM)))
                rows.sort(reverse=True); L.append(f'constructs {len(o)}: {sum(r[0]>0 for r in rows)} up, {sum(r[0]<0 for r in rows)} down by 4 bytes or more per occurrence'); L+=[f'  occ {n} {u:,.0f} -> {v:,.0f} ({d:+.1f})' for d,n,u,v in rows if d>0][:25]+[f'  occ {n} {u:,.0f} -> {v:,.0f} ({d:+.1f})' for d,n,u,v in rows if d<0][-10:]
            note(f'alloc {c} {a} -> {b} ({why})',L)
STACK=2<<20
def depth():
    i,n=map(int,A.part.split('/'))
    for c in CF:
        R={}
        for k in A.keys:
            names=[s for s in sh([exe(k,c),'shapes','--k',A.k]).stdout.split() if re.search(A.shapes,s)][i::n]; f=f'{W}/{k}.{c}.{i}.shapes'; open(f,'w').write('\n'.join(names)); t=time.time()
            at=0; R[k]={}
            while at<len(names):
                p=sh([exe(k,c),'depth',f,'--root',f'{W}/{k}.{c}.{i}.p','--skip',str(at),'--limit',A.limit]); last=None
                for l in p.stdout.split('\n'):
                    x=l.split('\t')
                    if x[0]=='BEGIN': last=x[1]
                    elif x[0]=='DEPTH': R[k][x[1]]=(x[2],x[3],int(x[4]),int(x[5]),[[int(z) for z in y.split(',')] for y in x[6:14]]); last=None
                    elif x[0] in('THROWN','TIMEOUT'): R[k][x[1]]=x[0]+' '+' '.join(x[2:]); last=None
                if last: R[k][last]=f'CRASH {p.returncode} '+p.stderr[:80].replace('\n',' ')
                at=max([names.index(z)+1 for z in R[k]],default=len(names)) if p.returncode else len(names)
            say(k,c,len(names),f'shapes {time.time()-t:.0f}s'); json.dump(R[k],open(f'{out(k,c)}.{i}.depth.json','w'))
        table(c,R)
def fit(r):
    """per phase (bytes per level, bytes at level 0); and the level at which 2 MB are used, with its phase"""
    v1,v2,n1,n2,d=r; P=[((b-a)/(n2-n1),a-(b-a)/(n2-n1)*n1) for a,b in d]; L=[((STACK-65536-c)/s if c<STACK-65536 else 0,PH[i]) for i,(s,c) in enumerate(P) if s>12]
    return P,min(L,default=(float('inf'),'-'))
def table(c,R):
    ks=list(R); a=ks[0]
    if A.full or len(ks)==1:
        for n,r in R[a].items():
            if isinstance(r,str): say(f'{n:<34} {r}'); continue
            P,(l,p)=fit(r); say(f'{n:<34} {r[0]:<16} limit {l:>7.0f} in {p:<8}'+' '.join(f'{PH[i]}={s:.0f}/{c0/1024:.0f}K' for i,(s,c0) in enumerate(P) if s>12 or c0>30000))
    for b in ks[1:]:
        L=[]; loss=[]; ch=0
        for n in R[a]:
            x,y=R[a][n],R[b].get(n)
            if isinstance(x,str) or isinstance(y,str) or y is None:
                if x!=y: L.append(f'{n}: {x if isinstance(x,str) else x[0]} -> {y if isinstance(y,str) else y and y[0]}')
                continue
            if x[:2]!=y[:2]: L.append(f'{n}: verdict {x[:2]} -> {y[:2]}')
            P,(lx,px)=fit(x); Q,(ly,py)=fit(y); g=[]
            for i,(u,v) in enumerate(zip(x[4],y[4])):
                if i==6 or i==7: pass
                if v[1]>u[1]*(1+A.tol)+600: g.append(f'{PH[i]} {P[i][0]:.0f}->{Q[i][0]:.0f} B/level, at {x[3]}: {u[1]:,}->{v[1]:,}')
            if lx!=ly and (ly-lx)/lx<-A.tol: loss.append(((ly-lx)/lx,f'LOSS {n}: {lx:.0f} -> {ly:.0f} ({(ly-lx)/lx*100:+.1f}%) {px}->{py}'))
            elif g: ch+=1; L.append(f'deeper, no loss: {n} (limit {lx:.0f}->{ly:.0f} {py}): '+'; '.join(g))
        loss.sort(); lim=[(fit(R[b][n])[1][0]/fit(R[a][n])[1][0]-1) for n in R[a] if not isinstance(R[a][n],str) and not isinstance(R[b].get(n,''),str) and fit(R[a][n])[1][0]not in(0,float('inf'))]
        head=f'{len(R[a])} shapes, {len(loss)} lose more than {A.tol*100:g}% of the inferred depth, {sum(z>A.tol for z in lim)} gain; {ch} deeper in some phase without a loss; largest change {min(lim,default=0)*100:+.2f}% / {max(lim,default=0)*100:+.2f}%'
        note(f'depth {c} {a} -> {b} part {A.part}',[head]+[z for _,z in loss]+L)
def cli():
    """KEY=<path of sharpyc>; the shapes are written by the first key's tool"""
    ks=[k.split('=',1) for k in A.keys]; tool=exe(ks[0][0],CF[0]); L=[]
    def ok(c,s,n):
        d=f'{W}/cli.{os.getpid()}'; shutil.rmtree(d,ignore_errors=True); sh([tool,'shape',s,str(n),d])
        e=dict(ENV) if not A.full else {k:v for k,v in ENV.items() if k!='DOTNET_TieredCompilation'}
        p=subprocess.run(['bash','-c','ulimit -c 0; ulimit -s 2048; exec "$0" "$@"',c,'emit','csharp',d+'/main.spy','-o',d+'/o.cs'],env=e,capture_output=True,text=True,errors='replace',timeout=600)
        if p.returncode in(134,139,-6,-11): return False
        return True
    for s in A.shapes.split(','):
        r=[]
        for k,c in ks:
            lo,hi=0,256
            while hi<60000 and ok(c,s,hi): lo,hi=hi,hi*2
            while hi-lo>max(2,lo*0.003): m=(lo+hi)//2; lo,hi=(m,hi) if ok(c,s,m) else (lo,m)
            r.append(lo); say(k,s,lo,f'{time.time()-T0:.0f}s')
        L.append(f'{s}: '+' -> '.join(map(str,r))+f' ({pct(r[0],r[-1])})')
    note(f'cli {" -> ".join(k for k,_ in ks)} 2 MB, optimised'+(' tiered' if A.full else ''),L)
def times():
    lst=fixtures(); env=preload(); c=CF[0]; ks=A.keys; runs=collections.defaultdict(list); order=[]
    for r in range(A.rounds): order+=ks if r%2==0 else ks[::-1]
    for j,k in enumerate(order):
        o=f'{W}/time.{j}.txt'; p=sh([exe(k,c),'fixtures',lst,o,'--take',A.take,'--passes',A.passes,'--warm','1'],env); runs[k].append(load(o))
        if p.returncode: sys.exit(p.stderr[-800:])
    def tot(d,ph): return sum(sum(v[3][i] for i in ph) for v in d.values())/1e6
    L=[]
    for lab,ph in [(PH[i],[i]) for i in SEM]+[('semantic',SEM),('whole',range(8))]:
        m={k:[tot(d,ph) for d in runs[k]] for k in ks}; base=statistics.median(m[ks[0]]); L.append(f'{lab:<9}'+'  '.join(f'{k} {statistics.median(v):,.0f} ms ({pct(base,statistics.median(v))}) [{min(v):,.0f}..{max(v):,.0f}]' for k,v in m.items()))
    x=[]
    for k in ks[1:]:
        for n in runs[ks[0]][0]: u,v=[statistics.median(sum(d[n][3][i] for i in SEM) for d in runs[z]) for z in (ks[0],k)]; x.append(v/u-1)
        L.append(f'{k}: median over the fixtures of the change of the semantic time {statistics.median(x)*100:+.2f}%'); x=[]
    note(f'time {c} {" ".join(ks)}: thread CPU, {A.rounds} rounds',L)
{'build':build,'frames':frames,'alloc':alloc,'depth':depth,'cli':cli,'time':times}[A.cmd]()
