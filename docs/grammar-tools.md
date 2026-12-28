# Grammar-based Tools

Reading a grammar, providing diffs, adding customizations (like defining a Unit of Work pattern)

Letting the AI only call these tools to modify code rather than writing files directly

```typescript
{
  type: 'write-method',
  class: 'MyClass',
  name: 'Handle',
  requiredUsings: ['System'],
  parameters: [{type: 'string', name: 'name'}, {type: 'int', name: 'age'}],
  body: `Console.WriteLine($"{name} is {age} years old");`
}
```

then, the tool would ensure that the method is declared in the class, without
breaking any existing features.

```csharp
using Some.Existing.Namespace;
using System;

public class MyClass
{
    public string? AnExistingProperty { get; init; }

    public void Handle(string name, int age)
    {
        Console.WriteLine($"{name} is {age} years old");
    }
}
```
