# Coding Guidelines

## C#

- Name every `CancellationToken` parameter and local variable `ct`.
- If any argument in a call is on a new line, put every argument on its own line, starting after the opening parenthesis.
- Use braces for every branch if an `if` has an `else` branch. Use braces around any `if` body that spans multiple lines.
- Use `IReadOnlyCollection<T>` for collections that do not need indexing or collection-specific methods.
- Do not use the `sealed` modifier.
- Use primary constructors only in records.
- Separate adjacent methods with exactly one blank line, including expression-bodied methods. Follow the same rule for adjacent properties and events.
- Separate logical blocks within methods with blank lines.
- Do not add code comments, except `// arrange`, `// act`, and `// assert` section comments in tests. Use clear names for methods, types, and variables. Extract a step into a descriptively named method when it makes the code easier to read.
- Check existing project extensions before writing a helper. Use `Any()` and `None()` to test for elements or an empty collection. Reserve `Count` for cases where the number matters.
- Make methods `private` when used only inside their declaring type and `public` when called from other types. Avoid `internal` methods.
- Group related statements by purpose, including in constructors, conditional branches and tests. Separate setup, execution and assertions with blank lines and `// arrange`, `// act`, `// assert` comments in tests.

## Project structure and dependencies

- Read neighboring files before implementing a change. Match their naming, namespaces, folder layout and division of responsibilities between types. Group related types in folders by responsibility as a project grows.
- Keep small records in the same file as the contract or implementation that uses them. Give types with substantial independent behavior their own files.
- Check what the target .NET version and existing dependencies support before adding a package. Prefer built-in APIs when they meet the requirements. Verify compatibility with existing data when replacing a library.
- In project files, match the surrounding path separators, indentation and grouping of references. Preserve blank lines between groups and before the closing project tag where the project uses them.
- Review the entire diff for consistency, including new files, tests, XAML and project files. Keep unrelated formatting changes out of the diff.

## WPF and UX

- Use existing screens in the same application as the design reference. Reuse their styles, theme resources, controls and navigation patterns, including flyouts for related Navigator settings.
- Explain the purpose of a new feature before describing its limitations. Keep important warnings visible near the relevant action.
- Give the primary action clear visual priority. Keep common options easy to reach and group advanced options in expandable sections. Align labels, values and actions, with consistent margins and more space between groups than within them.
- Render every new or changed XAML view with representative data and the application's actual resources. Inspect the output in each supported theme and at compact and typical window sizes. Check empty, populated, loading, error and expanded states where applicable, including long values and multiple selections.
- Check for clipping, overlap, unnecessary scrolling, poor contrast and controls moving out of reach. Fix issues and render the affected states again. Keep temporary preview applications and screenshots outside the repository. If rendering is unavailable, report what remains unverified.

## Database safety

- Treat local production PostgreSQL databases as read-only. Run write operations, migrations and restore tests against isolated disposable databases. Verify the target before running them.
