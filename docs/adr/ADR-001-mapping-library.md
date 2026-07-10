# ADR-001 — Object mapping: Riok.Mapperly, not AutoMapper

- **Status:** Accepted
- **Date:** 2026-07-10
- **Deciders:** Solution architect, project owner
- **Supersedes:** the `AutoMapper` line in the original technology spec

## Context

The original specification named **AutoMapper**. It cannot be used as written.

AutoMapper has no release that is simultaneously security-patched and permissively licensed:

| Version range | Problem |
| --- | --- |
| `< 15.1.1` (includes 12.x, 13.x, 14.x) | [GHSA-rvv3-g6hj-g44x](https://github.com/advisories/GHSA-rvv3-g6hj-g44x) — high severity (CVSS 7.5), denial of service via uncontrolled recursion |
| `>= 15.1.1` | Relicensed to **Reciprocal Public License 1.5** by Lucky Penny Software. RPL-1.5 is reciprocal copyleft: software built on it must publish its source, or a commercial licence must be purchased. |

Verified against the GitHub Advisory API and the `LICENSE.md` shipped inside `automapper.15.1.3.nupkg`.

`12.0.1` was the first version tried and `dotnet restore` emitted `NU1903` on every project referencing it.
Suppressing `NU1903` was rejected: `<NoWarn>NU1903</NoWarn>` is exactly the line a security reviewer
greps for, and it would ship a known-vulnerable dependency in a system that handles payroll and invoices.

## Decision

Use **[Riok.Mapperly](https://mapperly.riok.app/) 4.3.1**, Apache-2.0, with zero advisories.

Mapperly is a **source generator**. Mapping code is emitted as plain C# at compile time.

## Consequences

### Positive

- No licence obligation. Apache-2.0.
- No advisories, and structurally none of this class: there is no runtime reflection engine to
  recurse uncontrollably.
- **Mapping errors become build errors.** An unmapped destination property is a build warning; a
  renamed DTO member is a build error. AutoMapper surfaces both at runtime, typically on the one
  screen nobody smoke-tested.
- Zero runtime cost and no startup profile scan. Relevant across seven services.
- The generated code is readable and steppable in a debugger.

### Negative

- Less familiar to a developer who has only used AutoMapper. Mitigated: the mental model is nearly
  identical, and the generated source can be inspected.
- `[MapperIgnoreSource]` / `[MapperIgnoreTarget]` must be explicit where AutoMapper would silently
  ignore. This is the point, but it is more typing.
- Mapperly cannot map to a type it cannot see the constructor of. Domain entities with private
  constructors (all of ours) are mapped *from*, never *to* — which is correct anyway: entities are
  created through factory methods that enforce invariants, never by a mapper.

### Shape of the change

```csharp
// AutoMapper (as specced)
public sealed class EmployeeProfile : Profile
{
    public EmployeeProfile() => CreateMap<Employee, EmployeeDto>();
}

// Mapperly (as built)
[Mapper]
public sealed partial class EmployeeMapper
{
    public partial EmployeeDto ToDto(Employee employee);
}
```

## Alternatives considered

| Option | Rejected because |
| --- | --- |
| AutoMapper `15.1.3` under RPL-1.5 | Acceptable only if SmartERP's source is published. As closed-source company software it requires a paid licence — not a decision to make silently on the owner's behalf. |
| AutoMapper `13.0.1` + `<NoWarn>NU1903</NoWarn>` | Ships a known high-severity DoS and hides the warning. Fails a dependency scan. |
| Hand-written `ToDto()` extension methods | Zero dependencies and total control, but ~25 entities × ~3 DTO shapes is ~75 methods to hand-maintain. Mapperly generates exactly this and keeps it in sync. |
| Mapster | Viable (MIT). Mapperly chosen for compile-time diagnostics; Mapster's mapping is configured at runtime. |
