# Process records

Round charters and the plans that implemented them. These are the design-of-record for *why* the
tracker looks the way it does: issue bodies cite plan IDs (`P77a`), execution rows (`6c⁶⁷″`) and
ruling letters (`R-LK`) that resolve only here. They are excluded from the published docs site
(`mkdocs.yml` `exclude_docs`) and are not gated by `check_spec_blocks.sh`.

Policy (owner, 2026-11-06):

- `rounds/<charter>.md` is the live charter for a remediation round. It is edited in place at every
  batching call and committed with that call; git history replaces the per-call backup files the
  charter used to name. A condensation is a commit. The charter and `rounds/index.md` are the record
  of placements and rulings; neither is posted as an issue comment (owner, 2026-11-11).
- A plan is committed at every stage, on one branch with one pull request (owner, 2026-11-11; "The
  stage trail" below): a draft or a NEEDS REVISION pass that lived only in the gitignored
  `.claude/plans/` directory was lost with its container.
- A generated one-page index per batching call (group → issues → tier → execution position → current
  rulings with supersession chains resolved) is `rounds/index.md`, written by
  `python3 -m build_tools.process_index --write` and committed with the charter (CI runs `--check`).

## The stage trail

The shared rules for `/create-plan`, `/verify-plan`, `/implement-plan` and `/verify-implementation`
(owner, 2026-11-11):

1. **File of record.** `docs/process/plans/<plan-id>.md`, from the first draft on. Line 1 is the
   `<!-- DRAFT, not verified … -->` marker or a `/verify-plan` stamp; `/implement-plan` reads it and
   refuses a DRAFT or a NEEDS REVISION. Read it only after `git fetch origin && git pull --ff-only`:
   a stale checkout lacks it or holds an old copy. A branch with no upstream, a detached HEAD or one
   that cannot fast-forward is reported and left as it is (never reset, rebased or given an
   upstream); the fetched remote refs are then what is read. A plan's stages live on an unmerged
   branch until its pull request merges, so find and list plans from the remotes, not the checkout:
   - **Find:** `git log --remotes --source -1 --format='%h %S' -- docs/process/plans/<plan-id>.md`
     prints the newest commit touching the plan and one remote branch that holds it; read it there
     (`git show <branch>:docs/process/plans/<plan-id>.md`). Empty output: no remote branch has it
     (a mistyped id, or a working copy never committed); ask, never fall back to `dev`.
   - **List** the three newest, then find each as above:
     `git log --remotes --format= --name-only -- 'docs/process/plans/plan-*.md' | awk 'NF && !s[$0]++' | head -3`
2. **Working copy.** `.claude/plans/<plan-id>.md` (gitignored) is edited inside one session and copied
   over the file of record at each commit. With no working copy (a new container), copy the file of
   record back and drop the DRAFT marker; if both exist and differ beyond it, ask which is current.
3. **One branch, one pull request per plan.** Each stage (the draft, each verify pass, each revision)
   is a commit on the plan's branch, cut once from `origin/dev`, pushed after every commit. A `full`
   plan's stages share `claude/<group>-plan` and one pull request into `dev`; the implementation then
   lands on `claude/<group>` with its own. A `light` plan has no plan pull request: its stages are
   commits on `claude/<group>` and ride in the implementation's pull request. `/verify-implementation`
   commits onto the open implementation pull request; only when that has merged does its record go on
   a fresh `claude/<group>-verify` lane. Never stack on merged history.
4. **Commit.** Explicit pathspecs, `git diff --cached --stat` first, a subject of at most 72
   characters, the trailer the harness provides. A plan-stage commit stages the one plan file; a
   `full` generator group's stage-0 commits (contract §11) also ride the plan pull request and make
   it one that changes code: the session that opened it requests the independent review
   (`/implement-plan` › Cleanup and Report step 4), writes its line in the body, and merges (item 6).
5. **Pull request.** `/push`, then `gh pr create --base dev` (in a cloud session, the GitHub MCP
   `create_pull_request` tool or `gh api -X POST repos/<owner>/<repo>/pulls`). An implementation
   pull request's body names the plan, the gate `passed/failed/skipped @ sha (measured)`, **the issues
   it closes and the issues its work filed**, and its independent review line
   (`/implement-plan` › Cleanup and Report step 4). A cell found outside the plan's scope is filed
   as contract §10 says. The tip never carries the skip-ci marker (contract §6).
6. **Merge on green** (owner, 2026-11-11). The session that opened a pull request into `dev` merges
   it once every check at its tip has completed green (where path filters start no gate, the subject
   check alone) and, if it changes code, its `Independent review @ <sha>` line is current and its
   verdict is not `do not merge` (`/implement-plan` › Cleanup and Report step 4). It changes code when
   its diff touches `src/`, `build_tools/`, `.claude/scripts/`, `.claude/hooks/`, `.github/`,
   `docs/language_specification/` or the root `Directory.Build.props`, `Directory.Build.targets` or
   `global.json` (owner, 2026-11-20); any other pull request needs green alone. Green never stands in
   for a required review. A Dependabot pull request that changes only package manifests under `src/`
   (`*.csproj`, `packages.lock.json`) needs green alone (owner, 2026-11-17); that covers a security
   update's pin of a transitive dependency, a new `<PackageReference ... />` line (owner, 2026-12-11). Merge with a merge commit, the head sha the gate measured as the expected
   head, so a later push cannot ride in unmeasured. A red or a pending check is never merged over:
   the red is fixed, or — a flake with an open issue — its job is re-run once and the re-run decides.
   After the merge, `git pull origin dev`. `mainline` stays the owner's.

### No-plan lane

An issue whose charter tier is `band`, or that has no charter row and earns no §12 letter (a)–(e),
whose behaviour has an owner ruling (or needs none) and whose fix is contained, goes straight to a
pull request with a generated or differential test and its mutation record (Rule 12): no plan file,
no verify stage, the body and the independent review as in item 5, with `Refs #N` and the
`sharpy-issues` block (`build_tools/issue_block.py`) that `/close-issues pr:<N>` reads. A `light` or `full` group takes the plan path
(contract §12: no tier is lowered). After the merge, `/close-issues` closes the issue on evidence.

### Codex GPT-Sol review

Every pull request also gets a review by the Codex CLI on GPT-Sol (owner, 2026-12-04: "every PR gets
reviewed by GPT Sol too (if codex is available; prompt the user to install codex if not, unless they
say no codex this session)"). It is one more signal beside the independent review (item 6), never
in its place, and its findings are evidence, not verdicts.

1. **Setup.** No `codex` on PATH: ask the user to install it (`build_tools/setup_env.sh --with-codex`)
   unless they said "no codex this session". `codex login status` not logged in: start
   `codex login --device-auth` in the background and hand the user its URL and one-time code (valid
   15 minutes); they sign in in a browser. Out of usage (a usage-limit error): skip it, without
   waiting for the reset (owner, 2026-12-07).
2. **Run** in the background (10–20 minutes on a 7k-line diff), read-only, in a worktree at the head,
   on the newest `*-sol` slug `codex debug models` lists (`gpt-6.2-sol` on 2026-12-04):
   `codex exec -m <sol-model> -c model_reasoning_effort='"high"' -s read-only -C <worktree> -o <scratchpad>/codex-final.md - < <scratchpad>/codex-prompt.md`.
   `codex review --base` takes no prompt. The prompt names `git diff <base>...HEAD`, what the change
   does and the directions to hunt (wrong values, false refusals, crashes, emitter output that does
   not compile), and points at CLAUDE.md's Rule 2, the built `sharpyc` and `python3.15` as the
   oracle. It gets the diff, never the plan, so its read is independent (`/verify-plan` gives it the
   plan: that is what it reviews).
3. **Findings.** Each is reproduced with the built `sharpyc` and `python3.15` before it is acted on;
   one CPython agrees with is dismissed, one already filed is cited. A reproduced finding is applied
   or declined like the independent review's; a cell outside the change's contract is filed by
   class (contract §10).
4. **Record.** The body carries
   `Codex review @ <sha>: <model>; <n> findings, <r> reproduced, <a> applied, <f> filed, <d> dismissed`
   or `Codex review: not run (<the user's words>)`, or `Codex review: not run (out of usage)`. The
   review-line check reads only the `Independent review @` line.

### Review records

Every pull request, whatever it changes, has had `/simplify` and `/code-review` on its diff and the
Codex review above (owner, 2027-01-01). Where item 6 asks for an independent review, that one runs
`/code-review` and counts for it. Once their findings are settled, the last commit's message records
them with the other trailers, one line each (`git commit --allow-empty` if nothing is left to
commit; the body lines of items 5 and 6 stay as they are, and an empty commit makes none of them stale):

```
Review-Simplify: done; 2 applied, 1 declined
Review-Code: done; merge after fixes, 3 applied
Review-Codex: done; gpt-6.2-sol; 1 finding, reproduced, applied
```

- Without Codex: `Review-Codex: unavailable; out of usage` (or the reason). It never blocks.
- `done` is only for a review that ran on this change. A later commit that changes a file makes the
  lines stale; a clean merge of `dev` does not.
- Only the owner skips a requirement, each time in their own words; a session asks, and never decides
  it: `Review-Skip: simplify, codex-review; owner: "typo, just merge it"`. The names are `simplify`,
  `code-review`, `codex-review` and `pr` (a direct push, which the ruleset still refuses on `dev`).
  Like the other lines, a skip covers the change up to its commit, and only this pull request.
- `.claude/hooks/review_gate.py` checks this as a Claude Code hook (it refuses a push to `dev` or
  `mainline` and a merge without the lines, and has the owner confirm each skip when it is pushed;
  after other git commands or a push, it may ask for the push or merge in a command of its own) and
  in `.github/workflows/review-gate.yml`. Dependabot's commits and the release merge of `dev` need no
  lines. The file is the same in all of the owner's repositories.
- What was skipped: `git log --grep='^Review-Skip:' --format='%h %s%n%(trailers:key=Review-Skip)'`

### Every other change, and the release

The same lane shape holds for every change that is not a plan stage — a `/batch-issues` charter
call, a chore or band commit, a skill or doc edit, a version bump (owner, 2026-11-11): cut
`claude/<lane>` from `origin/dev`, commit there, `/push`, open a pull request into `dev`, and merge it
as item 6 says (a band commit that changes code waits for its review). `dev`
is the integration branch; nothing is pushed to it directly, and local `dev` advances only by
`git pull origin dev` after a merge. A process-mechanism change reads `rulings/mechanisms.yaml` whole
and appends its attempt in its pull request.

`mainline` is the release branch and is reached from `dev` only, never from a lane: the owner merges
`dev` into `mainline` (`Merge dev into mainline — release X.Y.Z`, or a pull request with base
`mainline` and head `dev`) once the version bump has merged into `dev` through its own lane
(`claude/bump-X.Y.Z`, `/bump-version`). A bump reaching `mainline` is the release cut: `auto-tag.yml`
tags it and dispatches `release.yml` (`/push` › 1.25). A sync in the other direction
(`Merge mainline into dev`) is also a pull request into `dev`. A session never merges into
`mainline` unless the owner said so in that session.

The predecessor charter (`rounds/remediation-round-2026-08-30-batching.md`, rulings R-A…R-AV) and the
plans that predate this policy were committed as they stood on the owner's machine (owner, 2026-11-07,
handoff D9 option B). Those plans carry no commit stamp and may include drafts, so a plan's own
checklist and verification record say how far it got, not its presence here.
