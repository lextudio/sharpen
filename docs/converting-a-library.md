# Converting a Java library

What it takes to turn a Java library into a C# one that can follow its upstream. What goes wrong on the way is in [pitfalls.md](pitfalls.md).

## Is it worth it?

Convert when there is no .NET library that is maintained well enough, the Java one is, and you need to follow its versions. Do not convert what a
small amount of C# over .NET can do.

Before you decide, look at what the library uses of the Java library and of others. `sharpen.Needs` lists it (types, members, how often):

```
java -cp <converter classes and jars> sharpen.Needs <source folder> <class path>
```

The support library has to provide each of these. Reflection, `ServiceLoader`, dynamic proxies, class loading and native code (JNA, JNI) have no
automatic counterpart.

## The repository of a converted library

| Path | What it is |
|---|---|
| `gen/convert.ps1` | the conversion, with `converter/Converter.psm1` from a checkout of this repository beside it |
| `gen/sources.json` | the Java repository and commit, its jars with their SHA-256, what is left out, what is written in C# instead |
| `gen/<name>.patch` | the changes of the Java sources |
| `gen/stubs/` | Java declarations (`native` methods) that stand for what exists in C# only |
| `<Library>/<Namespace>/` | the converted code. Never edited by hand |
| `<Library>/own/` | the code written in C# |
| `tests/` | tests against something that is not converted: the real program, the server, the protocol |

## Steps

1. **Pin the source.** Put repository and commit into `sources.json`. `Get-Sources` fetches it and applies the patch.
2. **Leave out** what you do not need, with `Remove-Listed`. It fails when a listed file is gone, so the list cannot get stale.
3. **Make it compile as Java.** `Convert-Java` first rewrites newer words of Java into older ones and runs `javac`. What `javac` refuses, change in
   the patch.
4. **Translate.** `Translated N of N files` is the goal. A `FAILED` line names the file; teach the converter the construct, or change the Java.
5. **Compile the C#.** For each error decide where it belongs:

   | Cause | Change |
   |---|---|
   | a member of the Java library is missing | `Sharpen/` |
   | the converter writes the construct wrongly | `converter/` |
   | the Java code relies on something that C# cannot express | the patch |
   | it needs .NET (sockets to an agent, cryptography, files of the system) | a stub, and a class in `own/` |

   Prefer the converter and the library: they help the next version and the next library. A patch has to be kept up to date for ever.
6. **Test against the outside world.** Compare with the original program or talk to a real server. Tests that only use the converted code on both
   sides pass when both sides are wrong in the same way.
7. **Package.** One `.nupkg` with a `.snupkg`, the licence and notices of the original library.

### Changing the Java sources

The work folder is reset on every run. Save your changes into the patch **before** you run the conversion again:

```
git -C gen/work/<checkout> diff > gen/<name>.patch
```

### After a change of the converter

Run it over every converted library and read the diff of the generated code. This is the cheapest test there is: a change that should fix one
construct shows at once where else it acts. See [pitfalls.md](pitfalls.md#a-change-of-the-converter-changes-behaviour-elsewhere).

## A library on top of a converted library

Put the sources of both into one folder and give `Convert-Java` the packages to write:

```powershell
Convert-Java $java $classes @{ 'org.eclipse.jgit' = 'NGit'; 'org.apache.sshd' = 'SshdSharp' } $target @('org.eclipse.jgit.transport.sshd')
```

The sources of the lower library are needed although they are not written: overridden names, visibility and variance are decided over all files
together. Convert them at the same commit and with the same patch as the assembly that the result is compiled against.

## C# instead of Java's ways

Where C# does something in another way than Java, the converter can write it as C# would. Each such style has a switch of its own, the sixth
argument of `Convert-Java`, and is on unless that says otherwise:

```powershell
Convert-Java $java $classes $roots $target -style @{ XmlDocs = $false }
```

| Style | What it does |
|---|---|
| `Properties` | getters and setters become properties |
| `XmlDocs` | Javadoc becomes the XML documentation that editors show |
| `Await` | `await` can wait for the library's futures |
| `Constants` | Constants and enum values are named as in C#: `MaxValue` for `MAX_VALUE` |
| `Events` | Listeners can be added as handlers of events |
| `Interfaces` | The names of interfaces begin with `I` |
| `Enums` | Groups of constants that a list names get enums, and overloads that take them |

Turning a style on or off can change the public interface of the library: code that uses it has to be adapted, and a published package needs a
new version.

### XmlDocs

The documentation of types and members is written as `///` comments; `{@link}`, `@param`, `@return`, `@throws` and `@see` become the elements of
XML documentation, and simple HTML too. A reference to something that C# cannot name stays text. To give the documentation to users of the
library, its project needs `<GenerateDocumentationFile>true</GenerateDocumentationFile>`; the warnings that the original text causes are CS0419
(a link to one of several overloads), CS1573 (not every parameter is described) and CS1591 (no comment at all).

### Streams

`InputStream` and `OutputStream` of the support library and `System.IO.Stream` stand for each other, so that `channel.SetOut(memoryStream)` and
`new StreamReader(channel.GetInvertedOut())` work. The streams stay those of Java inside, where the end of a stream is -1 and not 0. This is part
of the support library and has no switch: it changes nothing for code that does not use it.

### Collections

The collections of the support library are those of .NET too: a `java.util.Collection` is an `ICollection<T>`, a `List` an `IList<T>` and a `Map`
an `IDictionary<K, V>`, each with its read-only form, so they take `Count`, an index and LINQ. As .NET asks of a dictionary, `map[key]` throws for a
key that is not there, where `map.Get(key)` gives null. A `Set` is not an `ISet<T>`. This is part of the support library and has no switch.

### Constants

`static final` fields and enum values in capitals take the names of C#: `MAX_VALUE` becomes `MaxValue`, `SHA2_256` becomes `Sha2_256`. A constant
keeps its Java name where the new one is taken, as by a method or by another constant. `Name()` and `ValueOf()` of an enum, and the reflection of the
support library, still know the Java names (`[Sharpen.JavaName]`). Code that reflects with `System.Reflection` sees the new ones. The constants of the
support library itself, as `TimeUnit.SECONDS`, keep their names.

### Events

A listener is a public interface named `...Listener` whose methods return nothing. Where a type has `addXListener(L)` together with
`removeXListener(L)`, or an `add` that returns an object with `remove()`, it gets one event for each method of `L`:

```csharp
session.SessionClosed += closed => Console.WriteLine("closed");
repository.ListenerList.RefsChanged += change => Reload();
```

`-=` removes what `+=` added. The interfaces stay, and each has a class `Handlers` for those who want one listener for several methods. An event is
left out where its name is taken.

### Interfaces

`SessionListener` becomes `ISessionListener`, also a nested one. An interface keeps its name where the new one is a type beside it or an interface
of .NET such as `IDisposable`. The names that the support library gives (`GetSimpleName`) are still those of Java. The files keep the names of
the Java sources.

### Enums

Java passes many choices as `int`. Which constants belong together and what takes them cannot be found out, so a library lists it in a file that it
gives to `Convert-Java -enums`, one line for each enum: its name, `Class.PREFIX` of the constants, and the parameters that take them, as
`Class.method:parameter` or, for constructors, `Class:parameter`:

```
SshDisconnectReason org.apache.sshd.common.SshConstants.SSH2_DISCONNECT_ org.apache.sshd.common.session.Session.disconnect:reason org.apache.sshd.common.SshException:disconnectCode
```

The methods that take `int` stay. Beside the class of the constants comes `public enum SshDisconnectReason` and
`SshDisconnectReasonExtensions` with the overloads; constructors get one in their class. What returns such a value still returns an `int`. A line that
matches nothing stops the conversion.

### Time

`java.time.Duration` and `Instant` of the support library convert implicitly to and from `TimeSpan` and `DateTimeOffset`, so that
`Verify(TimeSpan.FromSeconds(10))` works. What .NET cannot hold is cut off: nanoseconds below its tick, and times beyond its range. This is part of
the support library and has no switch.

### Await

A future that is an interface `F<T>` with `addListener(L<T>)`, where `L` is a functional interface that is told the `T`, can be awaited. Where an
interface for one kind of result also has `verify()`, `await` gives what that returns and throws what it throws:

```csharp
ClientSession session = (await client.Connect("ada", "example.com", 22)).Session;
await session.Auth();
```

A `java.util.concurrent.Future` can be awaited with or without this style, through the support library (`using Sharpen;`).

### Properties

The getters and setters of the converted packages become properties: `session.getUsername()` is `session.Username`, and `channel.setOut(stream)`
is `channel.Out = stream`.

What becomes a property is decided as follows, in `converter/sharpen/Properties.java`:

- `getX()`, and `isX()` of a `boolean`, become `X` and `IsX`, together with everything that they override or implement.
- A switch whose name begins with an order, as `isAllowCreates()` with `setAllowCreates`, loses the `Is`: `AllowCreates`.
- `setX(v)` becomes the other accessor where it is declared in the same types, with the same modifiers and the type of the getter. Otherwise it
  stays a method.
- A getter stays a method if it changes something (`getByte()` of a buffer), if its name is taken (by a field, a nested type, another method or a
  member of `object`), or if one of its declarations is outside the converted packages, as `isOpen()` of `java.nio.channels.Channel`.

A library on top of a converted one is converted with the sources of both (see above). The types that are not written are decided about first and
alone, so that they get the same properties as in their own conversion.

## Replacing an existing C# library

When the result has to take the place of a C# library that people already use (as with [Bouncy Castle](https://github.com/lextudio/bc-csharp/tree/generated)),
matching its public interface is most of the work. There the generator reads the compiled C# library, finds for each Java type and member its
partner, takes what only the C# library has from its sources, and reports what still differs. Keep its assembly name, version and strong name key,
and give the support library a namespace of its own so that two converted libraries can be used together.

## Licences

The result is a translation of the original: it keeps its licence, its copyright lines and its notices.
