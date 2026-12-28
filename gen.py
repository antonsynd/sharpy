"""kind -> program of depth n"""
import sys
def nest(o,c,seed,n): return o*n+seed+c*n
M=lambda body,pre='': f"{pre}\ndef main():\n    {body}\n"
A='''class A:
    b: A?
    v: int
    def __init__(self):
        self.b = None()
        self.v = 1
    def m(self) -> A:
        return self
    def k(self, x: int, y: int = 2) -> A:
        return self
    def g[T](self, x: T) -> A:
        return self
    def o(self, x: int) -> A:
        return self
    def o(self, x: str) -> A:
        return self
    def q(self, x: A) -> A:
        return self
    def og[T](self, x: T) -> A:
        return self
    def og[T](self, x: T, y: T) -> A:
        return self
    property get p(self) -> A:
        return self
    def s(x: A) -> A:
        return x
    def ms(self) -> A?:
        return Some(self)
class C:
    n: C
    v: int
    def __init__(self, n: C):
        self.n = n
        self.v = 1
class E:
    n: object
    def __init__(self, n: E):
        self.n = n
    def __init__(self, n: int):
        self.n = n
    def __init__(self, n: str, k: int):
        self.n = n
class G[T]:
    n: T
    def __init__(self, n: T):
        self.n = n
class S0(A):
    def __init__(self, x: int):
        super().__init__()
@dataclass
class DC:
    n: object
def f(x: int) -> int:
    return x
def f2(x: int, y: int = 1) -> int:
    return x
def ov(x: int) -> int:
    return x
def ov(x: str) -> int:
    return 1
def ov(x: int, y: int) -> int:
    return 1
def g[T](x: T) -> T:
    return x
def g2[T](x: T, y: T) -> T:
    return x
def gl[T](x: list[T]) -> T:
    return x[0]
def og[T](x: T) -> T:
    return x
def og[T](x: T, y: T) -> T:
    return x
def va(*xs: int) -> int:
    return 1
def vl(*xs: int) -> list[int]:
    return [1]
def opt(x: int?) -> int:
    return 1
def ap[T](fn: () -> T) -> T:
    return fn()
def ap1[T, U](x: T, fn: (T) -> U) -> U:
    return fn(x)
def apo[T, U](x: T, fn: (T) -> U) -> U:
    return fn(x)
def apo[T, U](x: T, y: T, fn: (T) -> U) -> U:
    return fn(x)
def cur(x: int) -> object:
    return x
def ctorcall[T](fn: (str) -> T, x: T) -> T:
    return x
'''
U='''union Tr:
    case Leaf(v: int)
    case Nd(t: Tr)
'''
K={}
def k(name,limit=110):
    def d(fn): K[name]=(fn,limit); return fn
    return d
def call(name,o,c=')',seed='1',pre=A,limit=110,wrap='x = {}\n    print(x)'):
    K[name]=(lambda n:M(wrap.format(nest(o,c,seed,n)),pre),limit)
def chain(name,seed,link,pre=A,limit=100000,tail='',wrap='x = {}\n    print(x is None)'):
    K[name]=(lambda n:M(wrap.format(seed+link*n+tail),pre),limit)
B='''class N:
    b: N
    v: int
    def __init__(self, b: N):
        self.b = b
        self.v = 1
'''
K['ch_field']=(lambda n:B+f"def h(a: N) -> N:\n    return a{'.b'*n}\ndef main():\n    print(1)\n",100000)
K['ch_field_assign']=(lambda n:B+f"def h(a: N):\n    a{'.b'*n} = a\ndef main():\n    print(1)\n",100000)
chain('ch_prop','A()','.p')
chain('ch_method','A()','.m()')
chain('ch_method_arg','A()','.k(1)')
chain('ch_method_kw','A()','.k(1, y=2)')
chain('ch_method_kwonly','A()','.k(x=1)')
chain('ch_method_generic','A()','.g(1)')
chain('ch_method_overload','A()','.o(1)')
chain('ch_method_gen_overload','A()','.og(1)')
chain('ch_nc_field','a','?.b',wrap='a: A? = Some(A())\n    x = {}\n    print(x is None)')
chain('ch_nc_method','a','?.ms()',wrap='a: A? = Some(A())\n    x = {}\n    print(x is None)')
chain('ch_nc_method2','a','?.m()',wrap='a: A? = Some(A())\n    x = {}\n    print(x is None)')
chain('ch_str','"x"','.strip()')
chain('ch_str_arg','"x"','.replace("a", "b")')
chain('ch_clr_inst','StringBuilder()','.append("x")',pre='from system.text import StringBuilder\n')
chain('ch_clr_ext','xs','.skip(1)',wrap='xs: list[int] = [1]\n    for q in {}:\n        print(q)')
chain('ch_clr_ext_lambda','xs','.where(lambda v: v > 1)',wrap='xs: list[int] = [1]\n    for q in {}:\n        print(q)')
chain('ch_clr_datetime','DateTime(2020, 1, 1)','.add_days(1.0)',pre='from system import DateTime\n')
chain('ch_pipe','1',' |> f')
chain('ch_pipe_call','1',' |> f2(2)')
chain('ch_pipe_generic','1',' |> g')
chain('ch_index_method','q','.zs[0]',pre='class T:\n    zs: list[T]\n    def __init__(self):\n        self.zs = []\n',wrap='q = T()\n    x = {}\n    print(x is None)')
call('nc_plain','f(')
call('nc_kwarg','f(x=')
call('nc_default2','f2(',', y=2)')
call('nc_overload','ov(')
call('nc_overload_kw','ov(x=')
call('nc_generic','g(')
call('nc_generic_kw','g(x=')
call('nc_generic_expl','g[int](')
call('nc_generic2','g2(1, ')
call('nc_gen_overload','og(')
call('nc_gen_overload_kw','og(x=')
call('nc_generic_list','gl([',  '])')
call('nc_method','a.q(',seed='a',wrap='a = A()\n    x = {}\n    print(x is None)')
call('nc_method_generic','a.g(',seed='a',wrap='a = A()\n    x = {}\n    print(x is None)')
call('nc_method_gen_ov','a.og(',seed='a',wrap='a = A()\n    x = {}\n    print(x is None)')
call('nc_static','A.s(',seed='A()',wrap='x = {}\n    print(x is None)')
call('nc_ctor1','E(',seed='1',wrap='x = {}\n    print(x is None)')
call('nc_ctor_single','DC(',seed='1',wrap='x = {}\n    print(x is None)')
K['nc_ctor_c']=(lambda n:A+f"def h(c: C) -> C:\n    return {nest('C(',')','c',n)}\ndef main():\n    print(1)\n",110)
K['nc_ctor_c_kw']=(lambda n:A+f"def h(c: C) -> C:\n    return {nest('C(n=',')','c',n)}\ndef main():\n    print(1)\n",110)
call('nc_ctor_ov_kw','E(n=',seed='1',wrap='x = {}\n    print(x is None)')
call('nc_ctor_generic','G(',seed='1',wrap='x = {}\n    print(x is None)',limit=30)
call('nc_clr_static','Math.abs(',seed='-1',pre='from system import Math\n')
call('nc_clr_static_ov','Math.max(1, ',seed='2',pre='from system import Math\n')
call('nc_clr_static_str','Path.combine("a", ',seed='"b"',pre='from system.io import Path\n')
call('nc_clr_inst','sb.append(',seed='1',pre='from system.text import StringBuilder\n',wrap='sb = StringBuilder()\n    x = {}\n    print(x is None)')
call('nc_clr_inst_str','"a".`EndsWith`(',seed='1',pre='')
call('nc_clr_ctor','StringBuilder(str(',c='))',seed='1',pre='from system.text import StringBuilder\n',wrap='x = {}\n    print(x is None)')
call('nc_clr_ext','xs.concat(',seed='xs',wrap='xs: list[int] = [1]\n    for q in {}:\n        print(q)')
K['nc_some']=(lambda n:M("x: "+"("*(n-1)+"int"+"?)"*(n-1)+"? = "+nest('Some(',')','1',n)+"\n    print(1)"),110)
K['nc_some_opt']=(lambda n:M("x = "+nest('opt(Some(','))','1',n)+"\n    print(x)",A),55)
K['nc_some_or']=(lambda n:M("x = "+nest('g(Some(',').unwrap())','1',n)+"\n    print(x)",A),55)
K['nc_ok']=(lambda n:A+"def h() -> int !str:\n    return Ok("+nest('f(',')','1',n)+")\ndef main():\n    print(1)\n",100)
K['nc_ok_nest']=(lambda n:A+"def r(x: int !str) -> int:\n    return 1\ndef main():\n    print("+nest('r(Ok(','))','1',n)+")\n",55)
K['nc_ok_generic']=(lambda n:A+"def r[T](x: T !str) -> T:\n    return x.unwrap()\ndef main():\n    print("+nest('r(Ok(','))','1',n)+")\n",55)
K['nc_some_generic']=(lambda n:"def r[T](x: T?) -> T:\n    return x.unwrap()\ndef main():\n    print("+nest('r[int](x=Some(','))','1',n)+")\n",55)
call('nc_union','Tr.Nd(',seed='Tr.Leaf(1)',pre=U,wrap='x: Tr = {}\n    print(1)')
call('nc_builtin_abs','abs(',seed='-1',pre='')
call('nc_builtin_str','str(',seed='1',pre='')
call('nc_builtin_int','int(',seed='1',pre='')
call('nc_builtin_min','min(1, ',seed='2',pre='')
call('nc_builtin_list','list(',seed='[1]',pre='',limit=60)
call('nc_builtin_sorted','sorted(',seed='[1]',pre='',limit=110)
call('nc_builtin_sorted_key','sorted(',c=', key=lambda v: v)',seed='[1]',pre='',limit=110)
call('nc_builtins_abs','builtins.abs(',seed='-1',pre='import builtins\n')
call('nc_builtins_int','builtins.int(',seed='1',pre='import builtins\n')
call('nc_builtins_min','builtins.min(1, ',seed='1',pre='import builtins\n')
K['nl_ap']=(lambda n:M("x = "+nest('ap(lambda: ',')','1',n)+"\n    print(x)",A),110)
def lam(fn,n): return ''.join(f"{fn}(1, lambda v{i}: " for i in range(n))+'1'+')'*n
K['nl_ap1']=(lambda n:M("x = "+lam('ap1',n)+"\n    print(x)",A),110)
K['nl_apo']=(lambda n:M("x = "+lam('apo',n)+"\n    print(x)",A),110)
K['nl_plain']=(lambda n:A+"def w(fn: (int) -> int) -> int:\n    return fn(1)\ndef main():\n    print("+''.join(f"w(lambda v{i}: " for i in range(n))+'1'+')'*n+")\n",55)
K['nl_map']=(lambda n:M("x = "+nest('list(map(lambda v: v, ','))','[1]',n)+"\n    print(x)"),50)
K['nl_immediate']=(lambda n:A+"def w(fn: (int) -> int) -> int:\n    return fn(1)\ndef main():\n    print("+''.join(f"w(lambda v{i}: v{i} + " for i in range(n))+'1'+')'*n+")\n",55)
call('ns_spread','va(*[',c='])',seed='1')
call('ns_spread_call','*vl(',c=')',seed='1',wrap='x = va({})\n    print(x)')
call('ns_spread_gen','og(*(',c=',))',seed='1',limit=50)
K['nr_ctorref']=(lambda n:M("x = "+nest('list(map(int, ','))','["1"]',n)+"\n    print(x)"),50)
K['nr_ctorref_user']=(lambda n:M("x = "+nest('ctorcall(int, ',')','1',n)+"\n    print(x)",A),110)
K['al_ctor']=(lambda n:B.replace('b: N)','v: int)').replace('        self.b = b\n','').replace('    b: N\n','')+"type T0 = N\n"+''.join(f"type T{i} = T{i-1}\n" for i in range(1,n+1))+f"def main():\n    x = T{n}(1)\n    print(x.v)\n",100000)
K['al_ann']=(lambda n:"type T0 = int\n"+''.join(f"type T{i} = T{i-1}\n" for i in range(1,n+1))+f"def main():\n    x: T{n} = 1\n    print(x)\n",100000)
K['al_static']=(lambda n:A+"type T0 = A\n"+''.join(f"type T{i} = T{i-1}\n" for i in range(1,n+1))+f"def main():\n    x = T{n}.s(A())\n    print(x.v)\n",100000)
K['al_isinst']=(lambda n:A+"type T0 = A\n"+''.join(f"type T{i} = T{i-1}\n" for i in range(1,n+1))+f"def main():\n    x: object = A()\n    print(isinstance(x, T{n}))\n",100000)
K['al_isinst_tuple']=(lambda n:"type T0 = int\n"+''.join(f"type T{i} = T{i-1}\n" for i in range(1,n+1))+f"def main():\n    x: object = 1\n    print(isinstance(x, (T{n}, str)))\n",100000)
K['is_tuple']=(lambda n:M("x: object = 1\n    print(isinstance(x, "+nest('(int, ',')','str',n)+"))"),110)
K['is_tuple2']=(lambda n:M("x: object = 1\n    print(builtins.isinstance(x, "+nest('(int, ',')','str',n)+"))",'import builtins\n'),110)
P='import functools\ndef z('+', '.join(f"a{i}: int" for i in range(16))+') -> int:\n    return a0\n'
K['pt_nest']=(lambda n:M("x = "+nest('functools.partial(',', 1)','z',n)+"\n    print(x("+', '.join('1' for _ in range(16-n))+"))",P),15)
K['pt_arg']=(lambda n:M("x = "+nest('functools.partial(f, ',')()','1',n)+"\n    print(x)",'import functools\n'+A),50)
K['cc_curried']=(lambda n:A+"def main():\n    x = A()"+''.join('.m().k(A().v)' for _ in range(n))+"\n    print(x is None)\n",100000)
K['cc_ctor_field']=(lambda n:M("x = "+nest('f(A().k(','  ).v)','1',n)+"\n    print(x)",A),55)
K['cc_neg']=(lambda n:M("x = "+nest('f(-',')','1',n)+"\n    print(x)",A),55)
K['cc_cond']=(lambda n:M("x = "+nest('f(1 if True else ',')','1',n)+"\n    print(x)",A),55)
K['cc_super']=(lambda n:A+"class Z(C):\n    def __init__(self, c: C):\n        super().__init__("+nest('C(',')','c',n)+")\ndef main():\n    print(1)\n",100)

PRE2=A+"""def oo(x: int?) -> int:
    return 1
def oo(x: str, y: int) -> int:
    return 1
def go[T](x: T?, y: T) -> T:
    return y
def ogo[T](x: T?, y: T) -> T:
    return y
def ogo[T](x: T?, y: T, z: T) -> T:
    return y
def ores(x: int !str) -> int:
    return 1
def ores(x: int !str, y: int) -> int:
    return 1
def kw1[T](x: T, *, fn: (T) -> T) -> T:
    return fn(x)
def aplus[T](fn: () -> T, y: T) -> T:
    return y
class GL[T]:
    v: T
    def __init__(self, fn: () -> T):
        self.v = fn()
class GO[T]:
    v: T
    def __init__(self, x: T?, y: T):
        self.v = y
class EO:
    v: int
    def __init__(self, x: int?):
        self.v = 1
    def __init__(self, x: int?, y: int):
        self.v = 1
class SO:
    v: int
    def __init__(self, x: int?):
        self.v = 1
    def lm(self, fn: (int) -> int) -> int:
        return fn(1)
    def lg[T, U](self, x: T, fn: (T) -> U) -> U:
        return fn(x)
    def lo[T, U](self, x: T, fn: (T) -> U) -> U:
        return fn(x)
    def lo[T, U](self, x: T, y: T, fn: (T) -> U) -> U:
        return fn(x)
    def so(self, x: int?) -> int:
        return 1
    def so(self, x: int?, y: int) -> int:
        return 1
    def ss(self, x: int?) -> int:
        return 1
def dflt(xs: list[int]) -> int:
    return 1
def oflt(xs: list[int]) -> int:
    return 1
def oflt(xs: list[int], y: int) -> int:
    return 1
def ovl(fn: (int) -> int) -> int:
    return 1
def ovl(fn: (int) -> int, y: int) -> int:
    return 1
def vk(a: int, *xs: int?) -> int:
    return 1
"""
def two(name,o,c,limit=55,seed='1',pre=PRE2,wrap='x = {}\n    print(x)'):
    K[name]=(lambda n:M(wrap.format(nest(o,c,seed,n)),pre),limit)
two('r_ov_some','oo(Some(','))')
two('r_ov_some_kw','oo(x=Some(','))')
two('r_gen_some','go(Some(1), ',')',110)
two('r_gen_some_in','go(Some(','), 1)')
two('r_gen_some_kw','go(y=1, x=Some(','))')
two('r_genov_some_in','ogo(Some(','), 1)')
two('r_ov_ok','ores(Ok(','))')
two('r_ctor_some','SO(Some(',')).v')
two('r_ctorov_some','EO(Some(',')).v')
two('r_ctorgen_some','GO(Some(','), 1).v')
two('r_ctorgen_lam','GL(lambda: ',').v')
two('r_meth_some','o.ss(Some(','))',wrap='o = SO(Some(1))\n    x = {}\n    print(x)')
two('r_methov_some','o.so(Some(','))',wrap='o = SO(Some(1))\n    x = {}\n    print(x)')
two('r_variadic_some','vk(1, Some(','))')
two('r_listlit','dflt([','])')
two('r_ov_listlit','oflt([','])')
def lam2(fn,n,sep,wrap,pre=PRE2,close=')'):
    return M(wrap.format(''.join(fn+sep.format(i=i) for i in range(n))+'1'+close*n),pre)
K['l_ovl']=(lambda n:lam2('ovl(',n,'lambda v{i}: ','x = {}\n    print(x)'),110)
K['l_kwonly']=(lambda n:lam2('kw1(',n,'1, fn=lambda v{i}: ','x = {}\n    print(x)'),110)
K['l_meth']=(lambda n:lam2('o.lm(',n,'lambda v{i}: ','o = SO(Some(1))\n    x = {}\n    print(x)'),110)
K['l_methgen']=(lambda n:lam2('o.lg(',n,'1, lambda v{i}: ','o = SO(Some(1))\n    x = {}\n    print(x)'),110)
K['l_methgenov']=(lambda n:lam2('o.lo(',n,'1, lambda v{i}: ','o = SO(Some(1))\n    x = {}\n    print(x)'),110)
K['l_two']=(lambda n:lam2('aplus(',n,'lambda: ','x = {}\n    print(x)',close=', 1)'),110)
K['l_clr_select']=(lambda n:M("xs: list[int] = [1]\n    for q in "+''.join(f"xs.select(lambda v{i}: " for i in range(n))+'1'+')'*n+":\n        print(1)"),20)
K['l_map_user']=(lambda n:M("x = "+''.join(f"list(map(lambda v{i}: " for i in range(n))+'1'+', [1]))'*n+"\n    print(1)"),20)
K['l_filter']=(lambda n:M("x = "+nest("list(filter(lambda v: v > 0, ",'))','[1]',n)+"\n    print(1)"),50)
K['l_lamlam']=(lambda n:M("x: "+"() -> "*n+"int = "+"lambda: "*n+"1\n    print(1)"),110)
K['l_lambody_member']=(lambda n:lam2('ovl(',n,'lambda v{i}: v{i} + ','x = {}\n    print(x)'),55)
K['l_partial_lam']=(lambda n:M("x = "+nest('functools.partial(lambda a: a, ',')()','1',n)+"\n    print(x)",'import functools\n'),50)
K['c_compr']=(lambda n:M("x = "+nest('f(len([y for y in [','] ]))','1',n)+"\n    print(x)",A),25)
K['c_union_generic']=(lambda n:M("x: Bx[int] = Bx.W("+nest('g(',')','1',n)+")\n    print(1)","union Bx[T]:\n    case W(v: T)\n    case Z()\ndef g[T](x: T) -> T:\n    return x\n"),110)
K['c_union_explicit']=(lambda n:M("x = "+nest('Bx[object].W(',')','1',n)+"\n    print(1)","union Bx[T]:\n    case W(v: T)\n    case Z()\n"),110)
K['c_errcall']=(lambda n:M("x = "+nest('f("a", ',')','1',n)+"\n    print(1)",A),110)
K['c_errtype']=(lambda n:M("x = "+nest('f(str(','))','1',n)+"\n    print(1)",A),55)
K['c_errov']=(lambda n:M("x = "+nest('ov([',"])",'1',n)+"\n    print(1)",A),55)
K['c_walrus']=(lambda n:M("x = "+''.join(f"f(w{i} := " for i in range(n))+'1'+')'*n+"\n    print(1)",A),14)
K['c_callee_lam']=(lambda n:M("x = "+nest('(lambda: ',')()','1',n)+"\n    print(x)"),50)
K['c_nc_args']=(lambda n:M("a: A? = Some(A())\n    x = "+nest('a?.k(f(',') ?? 1)','1',n).replace(' ?? 1','')+"\n    print(x is None)",A),55)
K['c_index']=(lambda n:M("xs: list[int] = [1]\n    x = "+nest('xs[f(',')]','0',n)+"\n    print(x)",A),55)
K['c_dictget']=(lambda n:M("d: dict[int, int] = {1: 1}\n    x = "+nest('d.get(1, ',')','0',n)+"\n    print(x)",A),110)
K['i_member']=(lambda n:"class C0:\n    v: int\n    def __init__(self):\n        self.v = 1\n    def m(self) -> int:\n        return 1\n"+''.join(f"class C{i}(C{i-1}):\n    pass\n" for i in range(1,n+1))+f"def main():\n    c = C{n}()\n    print(c.v)\n    print(c.m())\n",100000)
K['i_ov']=(lambda n:"class C0:\n    def m(self) -> int:\n        return 1\n    def m(self, x: int) -> int:\n        return 1\n"+''.join(f"class C{i}(C{i-1}):\n    pass\n" for i in range(1,n+1))+f"def main():\n    c = C{n}()\n    print(c.m(1))\n",100000)
K['i_exc']=(lambda n:"class C0(Exception):\n    pass\n"+''.join(f"class C{i}(C{i-1}):\n    pass\n" for i in range(1,n+1))+f"def main():\n    c = C{n}()\n    print(c.message)\n    print(c.get_hash_code() == 1)\n",100000)
K['i_exc_absent']=(lambda n:"class C0(Exception):\n    pass\n"+''.join(f"class C{i}(C{i-1}):\n    pass\n" for i in range(1,n+1))+f"def main():\n    c = C{n}()\n    print(c.nope)\n    c.nope2()\n",100000)
K['i_super']=(lambda n:"class C0:\n    v: int\n    def __init__(self, v: int):\n        self.v = v\n"+''.join(f"class C{i}(C{i-1}):\n    def __init__(self, v: int):\n        super().__init__(v=v)\n" for i in range(1,n+1))+f"def main():\n    c = C{n}(1)\n    print(c.v)\n",100000)
L=lambda n,t:'list['*n+t+']'*n
def ty(name,f): K[name]=(f,100000)
ty('ty_param',lambda n:f"def h(a: {L(n,'int')}) -> int:\n    return 1\ndef j(a: {L(n,'int')}) -> int:\n    return h(a)\ndef main():\n    print(1)\n")
ty('ty_generic',lambda n:f"def h[T](a: {L(n,'T')}) -> T:\n    return h(a)\ndef j(a: {L(n,'int')}) -> int:\n    return h(a)\ndef main():\n    print(1)\n")
ty('ty_generic_ov',lambda n:f"def h[T](a: {L(n,'T')}) -> int:\n    return 1\ndef h[T](a: {L(n,'T')}, b: T) -> int:\n    return 1\ndef j(a: {L(n,'int')}) -> int:\n    return h(a)\ndef main():\n    print(1)\n")
ty('ty_ctor',lambda n:f"class G[T]:\n    def __init__(self, a: {L(n,'T')}):\n        pass\ndef j(a: {L(n,'int')}) -> int:\n    x = G(a)\n    return 1\ndef main():\n    print(1)\n")
ty('ty_overload',lambda n:f"def h(a: {L(n,'int')}) -> int:\n    return 1\ndef h(a: {L(n,'str')}) -> int:\n    return 1\ndef j(a: {L(n,'int')}) -> int:\n    return h(a)\ndef main():\n    print(1)\n")
ty('ty_clr',lambda n:f"from system.text import StringBuilder\ndef j(a: {L(n,'int')}, s: StringBuilder) -> int:\n    s.append(a)\n    return 1\ndef main():\n    print(1)\n")
ty('ty_lambda',lambda n:f"def h[T, U](a: {L(n,'T')}, fn: (T) -> U) -> U:\n    raise ValueError(\"x\")\ndef j(a: {L(n,'int')}) -> int:\n    return h(a, lambda v: v)\ndef main():\n    print(1)\n")
ty('ty_mismatch',lambda n:f"def h(a: {L(n,'int')}) -> int:\n    return 1\ndef j(a: {L(n,'str')}) -> int:\n    return h(a)\ndef main():\n    print(1)\n")
ty('ty_fn_generic',lambda n:f"def h[T](a: {'() -> '*n}T) -> T:\n    raise ValueError(\"x\")\ndef j(a: {'() -> '*n}int) -> int:\n    return h(a)\ndef main():\n    print(1)\n")
ty('ty_len',lambda n:f"def j(a: {L(n,'int')}) -> int:\n    return len(a)\ndef main():\n    print(1)\n")
ty('ty_method',lambda n:f"def j(a: {L(n,'int')}):\n    a.append(a[0])\n    a.where(lambda v: len(v) > 1)\ndef main():\n    print(1)\n")
ty('al_generic',lambda n:"type T0[X] = list[X]\n"+''.join(f"type T{i}[X] = T{i-1}[X]\n" for i in range(1,n+1))+f"def main():\n    x: T{n}[int] = [1]\n    print(len(x))\n")
ty('al_union',lambda n:"union Bx:\n    case W(v: int)\n    case Z()\ntype T0 = Bx\n"+''.join(f"type T{i} = T{i-1}\n" for i in range(1,n+1))+f"def main():\n    x = T{n}.W(1)\n    print(1)\n")
ty('al_partial',lambda n:A+"type T0 = A\n"+''.join(f"type T{i} = T{i-1}\n" for i in range(1,n+1))+f"def w(fn: () -> A) -> A:\n    return fn()\ndef main():\n    x = w(T{n})\n    print(1)\n")
def prog(kind,n):
    s=K[kind][0](n)
    return s
if __name__=='__main__':
    if sys.argv[1]=='all' or sys.argv[1]=='new':
        n0=sys.argv[2]; 
        for kd,(fn,l) in K.items():
            if sys.argv[1]=='new' and list(K).index(kd)<95: continue
            n=min(int(n0),l); p=f'{sys.argv[3]}/{kd}.{n}.spy'; open(p,'w').write(prog(kd,n)); print(p)
    else: print(prog(sys.argv[1],int(sys.argv[2])))
