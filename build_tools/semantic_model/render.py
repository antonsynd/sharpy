"""Turn a Config into a program (Sharpy, and its python twin) and into the output the model predicts.

The program is built from the shape alone and never from the model's verdict, so a measurement
cannot agree with the model by construction. Every frame that binds `x` prints it after the store
ran, and `main` prints the module's, so the output says which binding the store wrote. A read
prints what it read (`r`), and every binding holds its own value (the module 10, frame i 20 + i, a
rebound frame 40 + i), so the output says which binding the read saw, and when.
"""

from __future__ import annotations

import re
from typing import List, Optional, Tuple

from .binding import AFTER, WALRUS_HEADERS, Config, Judgement, facts, split

MODULE_VALUE, STORED = 10, 1


def frame_value(i: int) -> int:
    return 20 + i


def rebound_value(i: int) -> int:
    return 40 + i


def member_value(i: int) -> int:
    return 30 + i


def region_value(i: int) -> int:
    return 50 + i


def _region(region: str, i: int, inner: str = "", py: bool = False) -> List[str]:
    """The construct of frame i that binds `x` inside it (binding.REGIONS); with `inner`, a binder
    of `x` written in its body (slice 7), binding `x` to 60 + i."""
    if inner:
        nested = _region(inner, i)
        nested = [ln.replace(str(region_value(i)), str(60 + i)) for ln in nested]
        if region == "comp-target":
            return [f"_c = [[x for x in [{60 + i}]] for x in [{region_value(i)}]]"]
        outer = _region(region, i)  # its body is one `pass`: the nested binder replaces it
        indent = outer[-1][: -len("pass")]
        return outer[:-1] + [indent + ln for ln in nested]
    if region in WALRUS_HEADERS:  # the header alone, each arm one `pass` (a card's example)
        return _walrus_header(region, i, "", [], py)
    v = region_value(i)
    if region == "for-target":
        return [f"for x in [{v}]:", "    pass"]
    if region == "except-as":
        return [
            "try:",
            '    raise ValueError("v")',
            "except ValueError as x:",
            "    pass",
        ]
    if region == "with-as":
        return ['with open("/dev/null") as x:', "    pass"]
    if region == "match-capture":
        return [f"match {v}:", "    case x:", "        pass"]
    if region == "comp-target":
        return [f"_c = [x for x in [{v}]]"]
    if region == "comp-walrus":
        return [f"_c = [(x := {v}) for _k in [0]]"]
    return _block(
        region, [f"x: int = {v}"]
    )  # a declaration in a block body of that form


# A store to a binder's own target in its body (open item 21) stores a value of the target's type; the
# bed's other values are `int`, and the exception and file binders print a fixed `site 1` after it.
BINDER_STORE_VALUES = {"except-as": 'ValueError("s")', "with-as": 'open("/dev/null")'}


def _binder_body(region: str, i: int, use: str) -> List[str]:
    """The binder of frame i with the use in its body, a store or walrus to its own target (Frame.at)."""
    v = region_value(i)
    if region == "comp-target":  # the walrus is the element: `w [1]`, and nothing after it
        return [f'print("w", [(x := 1) for x in [{v}]])']
    if region in BINDER_STORE_VALUES:
        site = [f"x = {BINDER_STORE_VALUES[region]}", 'print("site", 1)']
    else:
        site = _site(use)
    outer = _region(region, i)  # its body is one `pass`
    indent = outer[-1][: -len("pass")]
    return outer[:-1] + [indent + ln for ln in site]


# A match expression's value: python has none, so its twin is a conditional expression over the same walrus.
_MATCH_VALUES = {"match-expression-walrus": ("match (x := {v}):", "    case 9: 0", "    case _: x"),
                 "match-expression-guard-walrus": ("match 1:", "    case 1 if (x := {v}) > 0: x", "    case _: 0")}
# The value of the expression that holds the walrus, which reads the name ("own").
_OWN_VALUES = {"list-walrus": "[x for _k in [0] if (x := {v}) > 0][0]",
               "set-walrus": "list({{x for _k in [0] if (x := {v}) > 0}})[0]",
               "dict-walrus": "{{1: x for _k in [0] if (x := {v}) > 0}}[1]",
               "dict-spread-walrus": "{{**{{1: x}} for _k in [0] if (x := {v}) > 0}}[1]",
               "generator-walrus": "sum(x for _k in [0] if (x := {v}) > 0)",
               "lambda-walrus": "(lambda: (x := {v}) * 0 + x)()"}


def _walrus_header(region: str, i: int, at: str, site: List[str], py: bool = False) -> List[str]:
    """A walrus header (binding.WALRUS_SITES) with the use at `at`; each test is chosen so that the arm
    holding the use runs, in Sharpy and in python alike."""
    v = region_value(i)

    def arm(here: str) -> List[str]:
        return _indent(site if at == here else ["pass"])

    after = site if at in ("after", "next") else []
    test = 99 if at == "else" else 0
    if region == "if-walrus":
        return [f"if (x := {v}) > {test}:"] + arm("body") + ["else:"] + arm("else") + after
    if region == "elif-walrus":
        lead = "_t" if at == "earlier" else "_f"
        return (["_t: bool = True", "_f: bool = False", f"if {lead}:"] + arm("earlier")
                + [f"elif (x := {v}) > {test}:"] + arm("body") + ["else:"] + arm("else") + after)
    if region == "and-walrus":
        return ["_t: bool = True", f"if _t and (x := {v}) > {test}:"] + arm("body") + ["else:"] + arm("else") + after
    if region == "or-walrus":
        return ["_f: bool = False", f"if _f or (x := {v}) > {test}:"] + arm("body") + ["else:"] + arm("else") + after
    if region == "while-walrus" and at == "else":
        return [f"while (x := {v}) > {test}:", "    pass", "else:"] + arm("else")
    if region == "for-walrus":
        return [f"for _v in [(x := {v})]:"] + arm("body") + ["else:"] + arm("else") + after
    if region == "with-walrus":
        return [f'with open(["/dev/null"][(x := {v}) - {v}]) as _fh:'] + arm("body") + after
    if region == "match-walrus":
        return [f"match (x := {v}):", "    case _:"] + _indent(arm("body")) + after
    if region == "guard-walrus":
        test = 99 if at == "later" else 0
        return (["match 1:", f"    case 1 if (x := {v}) > {test}:"] + _indent(arm("body"))
                + ["    case _:"] + _indent(arm("later")) + after)
    if region == "except-walrus":
        handler = ["except ValueError:", f"    if (x := {v}) > 0:"] if py else [f"except ValueError when (x := {v}) > 0:"]
        return ["try:", '    raise ValueError("v")'] + handler + (_indent(arm("body")) if py else arm("body")) + after
    if region in _MATCH_VALUES or region in _OWN_VALUES:
        value = [ln.format(v=v) for ln in _MATCH_VALUES.get(region, (_OWN_VALUES.get(region, ""),))]
        if py and region in _MATCH_VALUES:
            value = [f"x if (x := {v}) > 0 else 0"]
        return [f"_y: int = {value[0]}"] + value[1:] + ['print("r", _y)'] * (at == "own") + after
    if region == "while-walrus":
        return [f"while (x := {v}) > 0:"] + _indent((site if at == "body" else []) + ["break"]) + after
    if region in ("stmt-walrus", "stmt-walrus-var"):
        return [f"_w: int = (x := {v})"] + after
    raise ValueError(region)


def _decl(kind: str, value: int, py: bool) -> List[str]:
    kind = split(kind)[0]
    if kind in ("var", "field"):
        return [f"x: int = {value}"]
    if kind == "let":
        return [f"x = {value}"] if py else [f"let x: int = {value}"]
    if kind == "const":
        return [f"x = {value}"] if py else [f"const x: int = {value}"]
    if kind == "static":
        return [f"x = {value}"] if py else ["@static", f"x: int = {value}"]
    return []


def _site(use: str) -> List[str]:
    return {
        "store": ["x = 1"],
        "aug": ["x += 1"],
        "walrus": ['print("w", (x := 1))'],
        "global": ["global x", "x = 1"],
        "nonlocal": ["nonlocal x", "x = 1"],
        "read": [],
    }[use] + ['print("r", x)' if use == "read" else 'print("site", x)']


def _indent(lines: List[str]) -> List[str]:
    return ["    " + line for line in lines]


def _block(form: str, body: List[str]) -> List[str]:
    """A block of each form whose body runs exactly once, the same in Sharpy and in python."""
    if form in ("", "if"):
        return ["if True:"] + _indent(body)
    if form == "else":
        return ["if False:", "    pass", "else:"] + _indent(body)
    if form == "while":
        return ["while True:"] + _indent(body + ["break"])
    if form == "for":
        return ["for _i in [0]:"] + _indent(body)
    if form == "try":
        return ["try:"] + _indent(body) + ["except ValueError:", "    pass"]
    if form == "except":
        return ["try:", '    raise ValueError("v")', "except ValueError:"] + _indent(
            body
        )
    if form == "finally":
        return ["try:", "    pass", "finally:"] + _indent(body)
    if form == "match":
        return ["match 0:", "    case 0:"] + _indent(_indent(body))
    if form == "with":
        return ['with open("/dev/null") as _fh:'] + _indent(body)
    # TEST_FORMS: the walrus is the header's test, and the body prints what the walrus gave.
    shown = ['print("w", x)', 'print("site", x)']
    if form == "if-test":
        return ["if (x := 1) > 0:"] + _indent(shown)
    if form == "while-test":
        return ["while (x := 1) > 0:"] + _indent(shown + ["break"])
    raise ValueError(form)


# A keywordless declaration line: the `var` row, a block's declaration, a module variable, a class field.
_KEYWORDLESS = re.compile(r"^(\s*)x: int = (\d+)$", re.M)


def respell(program: str) -> str:
    """The program with every keywordless declaration spelled `var` (binding.SPELLING["ruled"]): the
    `var` row, a block's declaration, a module variable, a class field (`@static var` for a static)."""
    return _KEYWORDLESS.sub(r"\1var x: int = \2", program)


def render(c: Config, py: bool = False, cs: bool = False, spelling: str = "keywordless") -> str:
    """The Sharpy program of `c`; with `py`, its python twin; with `cs`, its C# twin (csharp.py),
    which only a shape csharp.no_twin gives no reason for has. `spelling` is binding.SPELLING's: the
    keywordless declaration today's compiler parses, or `var` (the spelling a ruled verdict is about)."""
    if spelling not in ("keywordless", "var"):
        raise ValueError(spelling)
    if spelling == "var" and not py and not cs:
        return respell(render(c))
    if cs:
        from .csharp import render_cs

        return render_cs(c)
    frames = c.frames
    calls: List[str] = []  # what `main` runs

    def inside(i: int) -> List[str]:
        """The statements of frame i's body."""
        frame = frames[i]
        last = i == len(frames) - 1
        lines: List[str] = []
        if frame.kind == "class":
            member = _decl(frame.binding, member_value(i), py)
            below = frame.binding.endswith(AFTER)  # a member declared below the method
            lines += [] if below else member
            if last:
                lines += [f"{c.use} x"]
            else:
                lines += child(i + 1, in_class=True)[0]
            lines += member if below else []
            return lines or ["pass"]
        below = frame.binding.endswith(AFTER)
        if frame.declared:
            lines += [f"{frame.declared} x"]
        if frame.kind == "def" and frame.binding in ("var", "let"):
            lines += _decl(frame.binding, frame_value(i), py)
        if frame.region and frame.at:  # the use sits in or beside the construct (open item 21)
            lines += (_walrus_header(frame.region, i, frame.at, _site(c.use), py) if frame.region in WALRUS_HEADERS
                      else _binder_body(frame.region, i, c.use))
        elif frame.region:
            lines += _region(frame.region, i, frame.inner, py)
        if last:
            lines += [] if frame.at else _site(c.use)
            if below:
                lines += _decl(frame.binding, frame_value(i), py)
        else:
            definition, call = child(i + 1, in_class=False)
            lines += definition
            if below:
                lines += _decl(frame.binding, frame_value(i), py)
            if frame.rebound:
                lines += [f"x = {rebound_value(i)}"]
            lines += call
        if frame.kind == "def" and frame.binding != "none":
            lines += [f'print("f{i}", x)']
        return lines

    def child(i: int, in_class: bool) -> Tuple[List[str], List[str]]:
        """(the lines that define frame i, the lines that run it), both in its parent's body."""
        frame = frames[i]
        if frame.kind == "def":
            params = (["self"] if in_class else []) + (
                ["x: int"] if frame.binding == "param" else []
            )
            args = str(frame_value(i)) if frame.binding == "param" else ""
            head = [f"def f{i}({', '.join(params)}) -> None:"] + _indent(inside(i))
            return head, [f"f{i}({args})"]
        if frame.kind == "class":
            return [f"class C{i}:"] + _indent(inside(i)), []
        if frame.kind == "block":
            if frame.form.endswith("-test"):
                return _block(frame.form, []), []
            return _block(frame.form, inside(i)), []
        shown = "r" if c.use == "read" else "w"
        body = "x" if c.use == "read" else "(x := 1)"
        if frame.kind == "lambda":
            typed = "g = " if py else "g: () -> int = "
            return [typed + f"lambda: {body}"], [f'print("{shown}", g())']
        if frame.kind == "comp":
            return [f"r = [{body} for _k in [0]]"], [f'print("{shown}", r)']
        raise ValueError(frame.kind)

    top: List[str] = []
    module_kind, module_order = split(c.module)
    declared = {
        "none": [],
        "var": [f"x: int = {MODULE_VALUE}"],
        "const": [f"x = {MODULE_VALUE}"] if py else [f"const x: int = {MODULE_VALUE}"],
        "let": [f"x = {MODULE_VALUE}"] if py else [f"let x: int = {MODULE_VALUE}"],
        "def": ["def x() -> int:", f"    return {MODULE_VALUE}"],
        "class": ["class x:", "    pass"],
    }[module_kind]
    if module_order == "above":
        top += declared
    if not frames:
        top += [f"{c.use} x"]
    else:
        first = frames[0]
        definition, call = child(0, in_class=False)
        top += definition
        if first.kind == "def":
            calls += call
        elif first.kind == "class" and len(frames) > 1:
            inner = frames[1]
            args = str(frame_value(1)) if inner.binding == "param" else ""
            calls += [f"C0().f1({args})"]
    if module_order == "below":
        top += declared
    if module_kind in ("var", "const", "let"):
        calls += ['print("mod", x)']
    top += ["def main() -> None:"] + _indent(calls or ["pass"])
    if py:
        top += ["main()"]
    return "\n".join(top) + "\n"


def predict(j: Judgement) -> Optional[str]:
    """The observation the model derives, or None where it derives none (a gap or a clash)."""
    if j.status != "derived":
        return None
    kind, what = j.verdicts[0]
    if kind == "refuse":
        return "refused:" + "|".join(what)
    if kind == "raise":
        return f"raises:{what}"
    c, f = j.config, facts(j.config, j.stage, j.model)
    if c.use == "read":
        return _predict_read(c, f, what)
    target = what[0]
    written = (
        None
        if target in ("new", "region")  # a binder's own target, or a walrus header's name (open item 21)
        else (f.fn if target == "own" else what[1] if target == "frame" else "module")
    )
    stored = lambda old: old + 1 if c.use == "aug" else STORED  # noqa: E731
    out: List[str] = []
    terminal = c.frames[-1].kind in ("lambda", "comp")
    if c.use == "walrus" and c.frames[-1].region == "comp-target" and c.frames[-1].at:
        return "runs:w [1]\n" + "".join(  # the walrus is the comprehension's element (render._binder_body)
            f"f{i} {frame_value(i)}\n" for i in reversed(range(len(c.frames)))
            if c.frames[i].kind == "def" and c.frames[i].binding != "none")
    if c.use == "walrus":
        out.append("w [1]" if c.frames[-1].kind == "comp" else "w 1")
    if not terminal:
        if written is None:
            out.append(f"site {STORED}")
        else:
            old = MODULE_VALUE if written == "module" else frame_value(written)
            out.append(f"site {stored(old)}")
    for i in reversed(range(len(c.frames))):
        frame = c.frames[i]
        if frame.kind == "def" and frame.binding != "none":
            out.append(
                f"f{i} {stored(frame_value(i)) if written == i else frame_value(i)}"
            )
    if c.module in ("var", "const", "let"):
        out.append(
            f"mod {stored(MODULE_VALUE) if written == 'module' else MODULE_VALUE}"
        )
    return "runs:" + "".join(line + "\n" for line in out)


def _predict_read(c: Config, f, what: Tuple) -> str:
    """What a read that runs prints: the value of the binding it saw, then every frame's own."""
    target = what[0]
    if target == "binder":  # variant binder-writes: a binder wrote a frame's or the module's variable
        return _predict_binder_write(c, what[1], what[2], what[3])
    if target == "own" and f.region_visible == f.fn:
        value = region_value(f.fn)
    elif target == "own":
        value = frame_value(f.fn)
    elif target == "frame" and f.region_visible == what[1]:
        value = region_value(what[1])
    elif target == "frame" and c.frames[what[1]].kind == "class":
        value = member_value(what[1])  # only a variant reads a member (class-is-not-closed)
    elif target == "frame":
        i, when = what[1], what[2]
        late = c.frames[i].rebound and when == "call"
        value = rebound_value(i) if late else frame_value(i)
    else:
        value = MODULE_VALUE
    out = [f"r [{value}]" if c.frames[-1].kind == "comp" else f"r {value}"]
    for i in reversed(range(len(c.frames))):
        frame = c.frames[i]
        if frame.kind == "def" and frame.binding != "none":
            own = region_value(i) if f.region_visible == i else frame_value(i)
            out.append(f"f{i} {rebound_value(i) if frame.rebound else own}")
    if split(c.module)[0] in ("var", "const", "let"):
        out.append(f"mod {MODULE_VALUE}")
    return "runs:" + "".join(line + "\n" for line in out)


def _predict_binder_write(c: Config, written, value: int, seen) -> str:
    """A read of `seen` (a frame index or "module") after a binder wrote `written` with `value`."""
    read = value if seen == written else MODULE_VALUE if seen == "module" else frame_value(seen)
    out = [f"r [{read}]" if c.frames[-1].kind == "comp" else f"r {read}"]
    for i in reversed(range(len(c.frames))):
        frame = c.frames[i]
        if frame.kind == "def" and frame.binding != "none":
            out.append(f"f{i} {value if written == i else frame_value(i)}")
    if split(c.module)[0] in ("var", "const", "let"):
        out.append(f"mod {value if written == 'module' else MODULE_VALUE}")
    return "runs:" + "".join(line + "\n" for line in out)
