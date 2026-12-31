# Pitfalls

What went wrong while converting JGit, its SSH module, Apache MINA SSHD and Bouncy Castle. Each entry says what you see, why, and what to do.

## Behaviour that changes silently

These compile. Only tests or a comparison of the generated code show them.

### `NullReferenceException` in an inner class while its base class is being constructed

Java sets the instance around an inner class, and captured variables, **before** the base constructor runs; a C# constructor sets fields **after** it.
A virtual method that the base calls from its constructor then sees `null`.

The converter finds these classes and gives them a primary constructor, whose field initializers run first. It prints
`Called before the instance around it is known: ...` when it cannot (more statements in the constructor, or several constructors); change the
Java sources then. Code that was tested does not prove its absence: in SSHD the affected path was one that no test reached.

### A `switch` falls through

An arrow rule (`case A -> x = 1;`) has no `break` in Java. The converter writes one. In the parser of Eclipse the expression of such a rule can be an
implicit `yield`; taking it for the end of the section once turned every rule into a fall-through (`goto case`).

### A change of the converter changes behaviour elsewhere

Both of the above were found by reading the diff of the generated code, one of them after all 203 tests had passed. Read it after every change of
the converter, for every converted library.

### The same name, another meaning

- `==` of two strings compares references in Java and contents in C#.
- `byte` is signed in Java.
- `startsWith`, `endsWith`, `indexOf` of strings are ordinal in Java; the .NET methods of the same name depend on the culture.
- `split` takes a regular expression.
- `close()` is not `Dispose()`, and a Java method `dispose()` does not mean what `using` expects.
- `Character.isWhitespace` and `char.IsWhiteSpace` differ.

The converter and `Sharpen` handle these; keep it in mind when you add a method to the library: implement what Java's documentation says, not what
the .NET method of the same name does.

### Global state that a library assumes to be its own

A program or test that sets a factory, an authenticator or a selector for the whole process has to put the old one back. A command that did not do
so made a later, unrelated request store empty files.

### A name that Java takes is unknown

`MessageDigest.getInstance("SHA512")` works in Java as `"SHA-512"` does. The support library knew one spelling, and every SSH signature failed. Where
a method looks something up by name, take all the names that Java's documentation and its providers take.

### A converted feature that no test runs may not work at all

It compiles, and the rest of the library passes its tests. Signing with SSH keys failed for every key until a test called it. Let each feature run
against the real program once before you publish it.

### `InvalidCastException`, or an `instanceof` that is never true

Java does not look at type arguments at run time, C# does. `x instanceof Consumer<?>` cannot become `x is Consumer<object>`, which is false for a
`Consumer<bool?>`, and a cast to `Map<object, object>` fails for a map of strings. The converter takes the arguments from the type of the operand, or
uses any argument for a parameter that is only given back, and otherwise stops with "C# cannot test or cast to". Then say the arguments in the Java
source, or ask something else: a marker interface, or a member that the type gets for it.

### `ServiceLoader` finds nothing

There is no lookup by name or by reflection, so that programs can be trimmed and compiled ahead (iOS). Whatever the Java library finds that way has
to be registered or constructed directly: replace the lookup in the patch.

## C# compile errors

### CS0507: cannot change access modifiers when overriding

A `protected internal` method of another assembly has to be overridden as `protected`. The converter does this for methods of the support library
and of libraries converted earlier; declare such methods `protected` in `Sharpen`.

### `IoResource<Path>` cannot be converted to `IoResource<object>`

Java says `IoResource<?>`. An interface that only gives its parameter back is declared `out T`, which the converter works out. Where the type also
takes the parameter, change the Java (keep the wildcard type, or name the parameter).

### A nested type cannot be found, for example `Proxy.Type` or `Authenticator.RequestorType`

C# does not allow a nested type and a method of the same name. The support library has such types at the top level (`ProxyType`), and the converter
has to be told: add the pair to `TYPES` in `Translator.java`.

### Ambiguous reference between `Sharpen.X` and `System.X`

`Path`, `Process`, `TimeoutException`, `List` and others exist in both. In code written in C#, qualify the name or add a `using` alias.

### A method of an interface is missing on a class

A default method of Java is only reachable through the interface in C#: `((Interface)value).Method()`.

## Java that the converter does not take

- `javac` errors after the rewriting of newer words: change the Java in the patch.
- A switch **expression** is rewritten only where it follows `return`. Elsewhere change the Java.
- Records, multi-catch, method references and arrow switches are rewritten.

## Things that look like conversion bugs but are not

Read the Java code before you change anything. Seen in JGit and MINA SSHD: an entry of `known_hosts` without a port counts for port 22 only, a new
entry is written with an empty line before it, and a missing file is asked about before it is created. Where the original really has a defect (tests
of Bouncy Castle found some), report it to its project and keep the correction in the patch until it is fixed there.

## Finding the place of an exception

Converted code often catches an exception and wraps it, so that the stack trace ends at the wrapper. A startup hook shows where it was thrown,
without a change of the program:

```csharp
internal class StartupHook {
    public static void Initialize() => AppDomain.CurrentDomain.FirstChanceException += (_, e) => {
        if (e.Exception is NullReferenceException) Console.Error.WriteLine(new System.Diagnostics.StackTrace(1, true));
    };
}
```

Build it as a class library and run the program with `DOTNET_STARTUP_HOOKS=<path to the dll>`.
