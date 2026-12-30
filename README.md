# Sharpen

Converts Java libraries to C#, as whole libraries and again for each of their versions, instead of by hand.

| Folder | What it is |
|---|---|
| `converter/` | The converter, written in Java over the parser of Eclipse, and `Converter.psm1`, the steps that every conversion has |
| `Sharpen/` | The support library, `LeXtudio.Sharpen`: what the converted code needs of the Java library, over .NET |

The converted code keeps the types and methods of Java, in the namespace `Sharpen`; what .NET itself creates, throws or prints has the .NET type.
Nothing is found by its name at run time, so that programs may be trimmed or compiled ahead.

## Documentation

- [Converting a Java library](docs/converting-a-library.md): the steps, the layout of the repository, where to correct what.
- [Pitfalls](docs/pitfalls.md): what goes wrong, by what you see.

## Who uses it

- [NGit](https://github.com/lextudio/ngit), Eclipse JGit in C#
- [SshdSharp](https://github.com/lextudio/sshd-sharp), Apache MINA SSHD in C#
- [Bouncy Castle](https://github.com/lextudio/bc-csharp/tree/generated), generated from the Java library

Bouncy Castle still has a copy of its own. The changes that it needed are in the branch `bouncycastle` and not merged yet.

## A conversion

It needs PowerShell 7, git and a JDK 25. The repository of the converted library names a commit of the Java library, has a patch with what is
changed in the Java sources, and a `convert.ps1` that imports `Converter.psm1` from a checkout of this repository beside it. That of SshdSharp is
a short example:

1. `Get-Sources` fetches the Java library and applies the patch.
2. `Convert-Java` rewrites newer words of Java into older ones, checks the result with `javac` and writes C#.
3. `Copy-Converted` puts the files into one folder for each namespace.

The result is never edited by hand. What is wrong is corrected in the converter, in the support library or in the patch.

## History

The commits before 2026 are those of the support library of the [original NGit](https://github.com/mono/ngit), which was converted by a tool of the
same name. The present converter and library were written anew in 2026 for NGit 8.

## License

BSD 3-Clause, see [LICENSE](LICENSE).
