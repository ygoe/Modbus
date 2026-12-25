# Unclassified.Modbus

A Modbus library for .NET (NuGet package `Unclassified.Modbus`) implementing a client for Modbus TCP and Modbus RTU over serial lines, and a Modbus TCP server.

## Build & test

The library targets .NET 9 and .NET 10. The solution is `Unclassified.Modbus.sln`.

```powershell
dotnet build Unclassified.Modbus.sln
dotnet test --project Unclassified.Modbus.UnitTests
dotnet test --project Unclassified.Modbus.UnitTests --filter "FullyQualifiedName~ModbusClientShould"
dotnet run --project ModbusClientDemo
dotnet run --project ModbusServerDemo
```

- `Directory.Build.props` sends all build output to `artifacts/` (`artifacts/bin/<project>/debug`, `artifacts/obj/...`), not to per-project `bin/obj`.
- `Directory.Packages.props` holds the versions of all NuGet packages (central package management). A `PackageReference` in a project file has no `Version`.
- The build is free of warnings; keep it that way.
- The library and the tests target `net9.0` and `net10.0`, the demo apps only `net10.0`. Library code must compile and behave the same on both runtimes, and `dotnet test` runs every test once per framework.
- Unit tests use MSTest on the Microsoft.Testing.Platform runner; see Unit test guidelines. `test-coverage.cmd` runs them with code coverage and creates an HTML report in `artifacts\coveragereport`.
- Every build of the library also packs it as a NuGet package (`GeneratePackageOnBuild`). The package metadata is in `Unclassified.Modbus.csproj`, and the root `README.md` is packed as the package readme, so it must exist and describe the current state of the library. `Unclassified.NetRevisionTask` sets the version from the git history at build time; don't add a `Version` property.
- `build-package.cmd` makes a clean release build of the library, which puts the package in `artifacts\package\release`. `build-client.cmd` publishes `ModbusClientDemo` as self-contained single files for Windows and Linux on ARM.

## Library constraints

- **.NET Native AOT compatible** (`IsAotCompatible=true` on the library). Do **not** introduce reflection, dynamic code, or anything that breaks trimming.
- Minimal or zero SBOM (besides .NET). The only package dependencies are `Microsoft.Extensions.Hosting.Abstractions`, `Microsoft.Extensions.Logging.Abstractions` and `System.IO.Ports`.

## Projects

- **Unclassified.Modbus** (net9.0 and net10.0, AOT-compatible): the library, with the client, its transports and the server described under Architecture.
- **Unclassified.Modbus.UnitTests** (net9.0 and net10.0): the MSTest tests; see Unit test guidelines.
- **ModbusClientDemo** (net10.0): a console app that reads from and writes to a device over TCP or a serial port. It is published trimmed as a single file.
- **ModbusServerDemo** (net10.0): a console app that runs a Modbus TCP server. It compiles `ModbusClientDemo/Util/ConsoleLogger.cs` as a linked file.

## Architecture

- **Message bodies:** Inside the library, a "request body" or "response body" is the device ID (unit ID) followed by the PDU (function code and data). Only the transport classes add and remove the framing (MBAP header for TCP, CRC for RTU).
- **Client:** `ModbusClient` is the public API (`Read`, `Write`, `ReadDeviceIdentification`). It encodes and decodes the PDUs, splits and merges address ranges within the protocol limits (`ModbusRange.Combine`), retries after busy responses, timeouts and other errors, and detects by trial whether a device only accepts the single or the multiple write function codes (`AlwaysWriteSingle`, `AlwaysWriteMultiple`). It holds one connection at a time behind a semaphore, so requests never overlap, and closes it after `IdleTimeout`.
- **Client transports:** Connections are created through `IModbusConnectionFactory`. The public `ModbusTcpConnectionFactory` and `ModbusSerialConnectionFactory` create the internal `ModbusTcpConnection` and `ModbusSerialConnection` (RTU). On Linux, the serial connection switches the driver to RS-485 mode (`Util/RS485.Linux.cs`).
- **Server:** Only Modbus TCP. `ModbusTcpListener` (also an `IHostedService`) accepts connections, reads MBAP frames through a `ByteBuffer` and passes each request body to a `ModbusRequestHandler`. Applications derive from that handler and override `ProvideReadData` and `ProcessWriteData`. `HandleRequest` returns the response length; 0 sends no response, -1 closes the connection.
- **Data model:** `ModbusCollection` holds `IModbusObject`s of a single `ModbusObjectType` by address, with typed accessors that span multiple registers (`GetInt32`, `SetSingle`, `GetString8` etc.). `ModbusRange` is an address range with an inclusive `EndAddress`.
- **Errors:** `ModbusException.Code` is a `ModbusError`. Values 1 to 255 are protocol exception codes that go on the wire; values above 255 are client-side errors (CRC, mismatches, incomplete responses) that never do.
- **Non-conforming devices:** Comments tagged `VIOLATION` (see the note at the top of `ModbusClient.cs`) mark code that deliberately deviates from the Modbus specification to work with real devices. Keep the tag on such code and do not "fix" it towards the specification.

## C# coding guidelines

### Format

- Tabs for indentation.
- File-scoped namespaces.
- Braces around a single-line body of an `if` statement are optional, but if any branch needs or has braces around the body, add them to all other branches as well. Always add braces around the body of other statements (loops, locks etc.).
- Wrap a method chain such as a LINQ query before each `.`, with one call per line, indented one level deeper than the statement. A short chain may stay on one line.
  ```csharp
  return connection.Requests
  	.Select(GetStartAndCount)
  	.Where(r => r.Count > 0)
  	.ToArray();
  ```
- Wrap a conditional expression after `?` and `:`, so that both stay at the line ends like other operators. A chained conditional starts on a new line and puts each condition with its result on one line, with the fallback last.
  ```csharp
  int length =
  	functionCode is 5 or 6 or 15 or 16 ? 6 :
  	(functionCode & 0x80) != 0 ? 3 :
  	3 + byteCount;
  ```

### Naming

- Name a boolean member, parameter or local as a statement, usually with `Is`, `Has` or `Use` (`IsOpen`, `IgnoreDeviceIdMismatch`).
- Name tuple elements in PascalCase, like properties: `(int StartAddress, int Count)`.
- Name a method that raises an event `Raise<Event>` (`RaiseResponseReceived` for the `ResponseReceived` event). Name an event handler method `Handle<Source><Event>`, or `Handle<Event>` if the class handles that event from a single source only, and name its parameters `sender` and `args`. An override of an `On<Event>` method that a base class defines keeps its name.
- Don't add the `Async` suffix to new asynchronous methods. Use it only to tell an asynchronous method from a synchronous one with the same name, or where an interface or base class prescribes it (`StartAsync` and `StopAsync` of `IHostedService`).

### Language

- `Nullable` and `ImplicitUsings` are enabled in all projects, each in its own `.csproj`; set them in new projects as well.
- Use the explicit language type keyword instead of `var` for simple types.
- Use `""` instead of `string.Empty`.
- Anchor a match of a whole string with `\z`, not `$`, which also matches before a final `\n`. Match ASCII digits with `[0-9]`, not `\d`, which matches any Unicode digit that `int.Parse` rejects.
- Catch specific exceptions. A broad handler (`catch (Exception)`, bare `catch` or an empty catch block) must not hide an exception without a discoverable reason: it logs the exception, handles it in an obviously proper way, e.g. by reporting an error result to the caller, or has a comment that says why the exception is ignored. A log call needs no additional comment. Rethrow with `throw;`, or wrap the caught exception as `InnerException` of a new one. Throw the most specific exception type that applies, e.g. `ArgumentNullException` rather than `ArgumentException`, and `UnreachableException` for a case that cannot happen.
- Never drop a `Task` unobserved: its exception would go unnoticed, or end the process if it escapes an `async void` method. Await or return it; a test that calls an asynchronous method is itself declared `async Task`.
- In the library, await with `.NoSync()` from `Util/TaskHelper.cs` instead of a plain `await` or `ConfigureAwait(false)`; CA2007 is enabled as a warning there.
- `CheckForOverflowUnderflow` is enabled in the library and `ModbusClientDemo`, so narrowing casts throw on overflow. Mask the value before casting (`(byte)(value & 0xff)`) or use `unchecked` where truncation or reinterpretation is intended.

### Structure

- Prefer early returns over nested conditions: handle invalid and trivial cases first and keep the main path at the lowest indentation level.
- Keep a member within 100 lines from its declaration to its closing brace; the XML doc comment above it does not count. About 50 lines fit on one screen and are the better size. A member that a task adds or makes longer must stay within the limit, so the task splits it: extract coherent parts into methods that return what they compute rather than set the caller's variables, so that every assignment stays visible in the caller.
- Group members in the existing `#region` blocks (`Private data`, `Constructors`, `Properties`, ...) and put new members into the matching one. `#endregion` repeats the region name.
- A file holds one main type and is named after it. An interface whose only implementation is the main type may precede it in the same file. Small types that belong to the main type, such as its `EventArgs` classes and the enums of its properties, go into the same file below it, or nested in it (`ModbusClient.RequestEventArgs`).
- Split a large class that serves several domains into partial class files named `<Class>.<Domain>.cs`. The main file `<Class>.cs` keeps the constructor and the fields and helpers that several parts share; a field or helper that only one part uses goes into that part's file.
- The first member of an enum is its default value: `None` (`ModbusObjectType.None`), `Unknown` or the natural initial state, such as `Off`.

### Messages

- Write log messages as message templates with named placeholders in PascalCase, never with string interpolation, and without a trailing period. A log message is a single statement: join a second part with a comma or semicolon instead of starting a new sentence.
- Write exception messages as a short sentence that names the problem and ends with a period: `"Invalid frame header."`, `"The collection is empty."`.

## General coding guidelines

- Code symbols (classes, functions, variables etc.), log messages (`ILogger`) and exception messages in English only.
- When adding new methods/functions, sections or similar to a set where existing entries are sorted in alphabetical order, also insert new elements in alphabetical order. When renaming elements, move them to maintain the sort order.
- Never use EN-DASH (U+2013), EM-DASH (U+2014) or MINUS (U+2212) in code comments; find other ways to phrase it, e.g. using colon, semicolon or a new sentence and use a regular hyphen for maths or exceptional cases.
- Keep lines within 100 chars, counting a tab as 4 columns. Go past that only where a break would hurt readability or deviate from similar lines nearby, and rarely past 120. An auto-property declaration such as `public Type Name { get; set; }` stays on one line even when it is longer: once it is wrapped, the formatter requires the accessor braces on lines of their own, which is worse.
- When wrapping calls, either move all call arguments together on the next line, or move each argument on its own line. Never place more than one argument in a line where all arguments span multiple lines. When wrapping arguments, always wrap the first argument and don't keep it on the line with the method name. Only deviate from this rule for groups of adjacent short arguments that belong together, e.g. coordinates with x and y, or maps with key and value, and where the line length limit is not exceeded.
- Files use CRLF line endings unless LF endings are necessary (e.g. for Bash scripts), and `.gitattributes` disables git's line ending normalization, so write new and edited files with CRLF. A tool that can only write LF endings needs a conversion of each file it creates to CRLF, with `unix2dos <file>...` in Git Bash, which keeps UTF-8 without BOM; edits keep a file's existing endings.
- Files use UTF-8 encoding without BOM.

## Comment policy

- Comments in English only.
- Wrap comments at 100 chars, with tab indentation of 4 columns, if the comment is multiple lines long. Single-line comments up to 120 chars are acceptable inside a body. Exceeding that makes side-by-side comparisons harder to read.
- Preserve existing comments verbatim unless your own change makes them incorrect.
- Don't compare with a previous version of the code, only mention what is there now.
- When mentioning a code symbol (e.g. an enum flag like "Complete" in PascalCase) that happens to be an adjective or other existing word, preserve the symbol's casing for differentiation.
- Magic values:
	- A literal a reader cannot name gets its name, not a sentence: `15   // WriteCoils`. If the value appears in several places, consider giving it (and related values) a named constant instead of a comment.
	- A literal needs a reason only when a reader cannot tell from nearby code whether it is right: a margin or timing threshold, a value that must match something outside this file, or an exception carved out of a range.
	- A size or count whose only job is to fit its content needs neither; if it is wrong, the result shows it.
	- When the non-obvious part is the approach rather than the number, that is a rejected alternative, not a magic value.
- When you find a comment that already disagrees with the code, treat it as a bug to report, not a wording problem to fix silently. Possibly the code is wrong.
- When you find commented-out code that would need to be updated with your changes, report it.
- Do not invent a rationale to fill a comment; if the reason is unknown, state only what is known.

### Comments inside a body

- Only comment code whose purpose isn't obvious from naming.
- One short line per comment; no full sentences, no trailing periods.
- A comment that carries a reason rather than a label may run longer and be written as sentences, with normal punctuation.
- Never restate what the code does ("// increment counter").
- Don't add comments to code that had none, unless the logic is non-obvious.
- A comment explaining an absence has nothing to attach to, so it has to be phrased as a statement about what is there.
- Put three spaces between code and a trailing `//` comment on the same line.

### Function and class header comments

- Open with one short line, phrased so that someone scanning search results can tell whether it is relevant to them:
	- third person without a subject for anything that acts (`Writes the value to the file.`) or defines (`Defines the supported protocols.`)
	- a plain noun phrase for anything that only holds a value (`The unique ID of the dashboard.`)
- Use one of the two forms throughout a type; do not mix `Gets or sets the ...` and `The ...` for properties in the same class. In an existing type, keep the form it already uses (most types here use `Gets or sets the ...`).
- Add more only where a reader needs it in order not to break the code, and cannot get it from the code itself or its immediate surroundings (examples below). Having nothing to add is the normal case.
	- an ordering constraint
	- an invariant
	- coupling to something in another file
	- a protocol detail
	- an approach that was tried and does not work
	- why something a reader would expect to find is deliberately absent
- Prefer explaining why over what. The test is whether a reader could recover the sentence at a glance from the body itself; if they could, cut it.
- When adding or changing a public, protected or exported member, give it a comment that at least states what it does. Also describe private members where it provides value and cannot easily be derived from the code. Prefer a more descriptive name over a simple description, e.g. `pendingRequests` instead of `requests` with a comment stating "the requests that are pending".
- Use XML doc comments with a `<summary>` element for the most important part and an optional `<remarks>` for details or the why. `<param>` and `<returns>` may be omitted if obvious from the names; but must be complete if used. An `async Task` method without a true return value needs no `<returns>`. Keep `<param>` tags and contents in one line and indent wrapped lines with two spaces. Use `<para>` for longer remarks.
- In XML doc comments, refer to types and members with `<see cref="..."/>` and to parameters with `<paramref name="..."/>` (or `<typeparamref name="..."/>`), so the references follow renames.
- The library generates its XML documentation file (`GenerateDocumentationFile`), so the build warns about a public or protected member without a doc comment (CS1591), an ambiguous or unresolved `cref` (CS0419, CS1574) and a `<param>` tag that does not match the parameters (CS1572, CS1573). A change adds none of these warnings to the members it touches.

## Unit test guidelines

### Projects and naming

- Unit tests live in `Unclassified.Modbus.UnitTests/` (MSTest). A test class is named `XxxShould` after the type whose behaviour it shows.
- A test where the operation reports to its caller that it did not do what was asked (it throws, returns an error result or `false` from a `Try` method, or a request handler sends an exception response) goes into a second class `XxxShouldFailTo` next to it. Its method name is the attempted operation with the condition that prevents it, completing that sentence (`ModbusCollectionShouldFailTo.SetStateInRegisterCollection`), not the check that detects it. A type gets an `XxxShouldFailTo` class only when it has such tests. Such a test may also check that the operation changed nothing, e.g. that no request was repeated.
- A test where the type declines, ignores, skips or limits something without reporting it shows ordinary behaviour and stays in `XxxShould`, named with the verb of the outcome (`IgnoreMoreRegistersThanRequested`). What a failed operation actively does besides reporting the failure, such as closing the connection, is also a behaviour of its own in `XxxShould` (`CloseConnectionAfterCrcError`).
- Each `[TestMethod]` covers exactly one behaviour. Name it in concise PascalCase that completes the `XxxShould` sentence, without articles unless the name would be misread without them (`RetryAfterBusyResponse`, not `RetryTheRequestAfterABusyResponse`).
- A behaviour is what the code must do on one input or event, with all its required effects, which a test may check with several assertions. Parts of a test that depend on conditions of their own, which could each be varied and tested apart, belong into tests of their own.
- A test file mirrors the directory and namespace of the type under test: `Unclassified.Modbus/Util/ByteBuffer.cs` is tested in `Unclassified.Modbus.UnitTests/Util/ByteBufferShould.cs`, namespace `Unclassified.Modbus.UnitTests.Util`. Split a large test class into partial class files by domain, like other classes.
- A type whose tests would make one class too large, or that has tests with a different setup, may have one test class per entry point or domain, named `<Type><Domain>Should` (`ModbusTcpListenerConnectionShould` for the frames that `ModbusTcpListener` receives). Tests of a client and a server working together are named after that combination (`ModbusTcpClientServerShould`).
- Variants of one behaviour are `[DataRow]`s of one test method, or `[DynamicData]` where several tests share the rows, not separate methods.
- Separate arrange, act and assert by blank lines.
- A test method has a one-line `<summary>` that says what it checks ("Checks that ..."), and may add what its name cannot say. A test class has a one-line summary on its main part, and `<remarks>` where a reader needs them to understand its setup.

### Assertions

- Assert only with the `Assert` class, never with `CollectionAssert` or `StringAssert`: `Assert` has the string checks (`StartsWith`, `EndsWith`, `Contains`, `MatchesRegex`) and the collection checks.
- Write the expected elements of a collection as a collection expression: `Assert.AreSequenceEqual<byte>([0x03, 0x00, 0x01], body)`. `AreSequenceEqual` compares in order, or in any order with `SequenceOrder.InAnyOrder`, and accepts any sequence as the actual value, so it needs no `ToArray()`. Use it for every collection whose elements compare by `Equals`, such as strings and numbers.
- Use `Assert.AreEquivalent` only to compare structured objects by content, such as a `RequestEventArgs` or a list of them, which have no value equality. It compares in order and deeply: it recurses into public properties and fields, nested collections and dictionaries, and ignores an `Equals` override that comes without `IEquatable<T>`. Don't use it for collections of values: it is ambiguous with its span overloads when the actual value is an array, and it has no option to ignore the order.
- Assert an expected exception with `Assert.ThrowsExactly<T>` (or `ThrowsExactlyAsync<T>`), which returns the exception for further checks of its message. The exact type is part of the behaviour that callers rely on (`ModbusException` with its `Code`). Use `Assert.Throws<T>` only where the code under test promises a base type and leaves the derived type open.
- Use the most specific assertion method for the expectation (`IsFalse`, `IsNull`, `HasCount`, `IsEmpty`, `Contains`, `IsLessThan`, `EndsWith` etc.) rather than `Assert.AreEqual` or `Assert.IsTrue` with a computed value, so that a failure reports the actual value and the MSTest analyzers raise no suggestion.

### Where test knowledge goes

- This file only holds what applies to more than one test class. A detail of one test helper goes into the helper's header comments, and a detail of one test class into its `<remarks>`.

### Test project setup

- The library makes its internal types visible to the test project with `InternalsVisibleTo` (in `Unclassified.Modbus.csproj`), so tests call them directly instead of making them public.
- Run the tests with `dotnet test --project Unclassified.Modbus.UnitTests`. `global.json` selects the Microsoft.Testing.Platform runner, so the test project must keep `EnableMSTestRunner`.
- A test class that needs its `TestContext` declares the property `public TestContext TestContext { get; set; }` in its main file, not as a constructor parameter. The property follows the fields and precedes the constructor and the other members. In a file that groups its members in `#region` blocks, it goes into a `Properties` region, after the `Private data` region if there is one. MSTest sets the property on each new instance of the class before it runs the test. Pass `TestContext.CancellationToken` only to a parameter that means "stop waiting", never to one that cancels the operation under test as part of its behaviour.

### Test doubles

- Use real collaborators, not a mocking library. Where a test needs to observe or replace a collaborator, a small helper derives from the real type or implements the real interface: `FakeConnection` records the request bodies of a `ModbusClient` and answers them with a function, and `MemoryRequestHandler` serves Modbus objects from dictionaries.
- The network is real: TCP tests connect over the loopback interface to a `ModbusTcpListener` or to a `ScriptedServer`, whose responses the test writes byte by byte. They listen on port 0, so that parallel tests get their own ports, and wait no longer than `TcpHelper.NetworkTimeout`.
- Keep shared test setup in helpers in a `TestSupport/` directory of the test project, namespace `Unclassified.Modbus.UnitTests.TestSupport`, which the test project imports globally. Test classes import static helper classes such as `ClientHelper` with `using static`.

### Test data

- Feed the code under test its data the way it receives it in operation. Data that arrives by another path can have a different shape or timing, and the test would fail, or pass, for a reason that does not occur in operation.
- Write request and response bodies and frames as byte arrays in the order they go on the wire, so that a reader can compare them with the Modbus specification.
- Show the values that the expected result depends on in the test itself, not only as a helper's default. Otherwise a change of the default breaks the test or, worse, lets it pass without checking anything.

### Shared state

- A test never depends on what an earlier test left behind: it creates the client, the listener and the connections it needs itself.
- Tests run in parallel per method (`MSTestSettings.cs`). Mark a test that changes static state `[DoNotParallelize]`, on the line of `[TestMethod]`: `[TestMethod, DoNotParallelize]`.
- A test that changes static state restores it in `finally`, in addition to being marked `[DoNotParallelize]`, so that later tests see the original value.
