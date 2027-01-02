"""What the gates of the semantic model's pieces share."""

from __future__ import annotations

import functools
import types

import pytest

# Every how many shapes of a piece, in the order of their keys, the live test measures one again.
LIVE_EVERY = {"flow": 42, "types": 53, "calls": 73, "overloads": 61, "inference": 45, "order": 55, "later": 47, "fields": 40}


def strings_of(code: types.CodeType) -> set:
    """Every string constant of a function's code, nested functions included."""
    found = set()
    for c in code.co_consts:
        if isinstance(c, types.CodeType):
            found |= strings_of(c)
        else:
            found |= {x for x in (c if isinstance(c, (tuple, frozenset)) else (c,)) if isinstance(x, str)}
    return found


def names_of(fn) -> set:
    """Every string a function can compare a row's name with: its code's constants, and its defaults
    (a guard written `lambda s, f, hosts=("class",): s.host in hosts` names a row too)."""
    found = strings_of(fn.__code__)
    for default in (fn.__defaults__ or ()) + tuple((fn.__kwdefaults__ or {}).values()):
        found |= {x for x in (default if isinstance(default, (tuple, list, set, frozenset)) else (default,))
                  if isinstance(x, str)}  # fmt: skip
    return found


def readers(facts: type, *methods: str) -> list:
    """The properties of a piece's `Facts`, and these of its methods, each with the function that names_of reads."""
    return [(n, getattr(f, "fget", None) or getattr(f, "func", None) or f) for n, f in vars(facts).items()
            if isinstance(f, (property, functools.cached_property)) or n in methods]  # fmt: skip


def kind(observation: str) -> str:
    """The observation without what was printed: `runs`, or the refusal, the error or the crash."""
    first = observation.split("\n")[0]
    return "runs" if first.startswith("runs:") else first


def allows(said, seen: str) -> bool:
    """`seen`, what ran or every error code of a program, is what the model says: that runs, or it allows each of the codes."""
    return seen in said if seen.startswith("runs:") else {f"refused:{c}" for c in seen.split(",")} <= set(said)


def need_a_compiler() -> None:
    """Skip a live test where no compiler is built; any other failure to measure is an error."""
    from build_tools.ruling_evidence import EvidenceError, sharpyc_path

    try:
        sharpyc_path()
    except EvidenceError as exc:
        if "no built compiler" in str(exc):
            pytest.skip(str(exc))
        raise
