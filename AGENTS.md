# Guide for coding agents

- Read [README.md](README.md) first, then [docs/converting-a-library.md](docs/converting-a-library.md).
- Before you fix an error of a conversion, search [docs/pitfalls.md](docs/pitfalls.md). Add to it what cost you time: what one sees, why, what to do.
- Converted code is never edited by hand. Correct the converter, `Sharpen/` or the patch of the converted library.
- After a change of the converter, run it over every converted library and read the diff of the generated code.
- `Sharpen/` does what the documentation of Java says. Nothing is found by name or by reflection at run time.
