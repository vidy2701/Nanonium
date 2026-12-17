# AGENTS.md: rules for AI agents and contributors working on Nanonium

- **Measure before claiming.** A performance change needs before/after numbers from the scripted benchmark (3 runs, `benchcompare.py`). No numbers, no "faster".
- **One change, one switch.** New behaviour goes behind a `LARP_*` switch, off by default, until it wins on hardware. Revert first when something regresses.
- **No binaries or game content in git.** No `.exe`, `.dll`, `.pdb`, `.zip`, game files, dumps or trademarked logos. Release builds go in GitHub Releases.
- **Shader cache impact:** anything under `crates/larp-shader/` or `shaders/` changes users' caches; say so. New `crates/larp-shader/src/` modules must be registered in `larp_shader::sources()`.
- **Keep the AMD paths gated.** AMD-only workarounds stay behind the vendor checks so other cards keep working.
- **Write like a person.** Plain, specific, British spelling, no filler.
- **Never add personal data** (real names, user paths, emails) to code, logs, docs or commits.
