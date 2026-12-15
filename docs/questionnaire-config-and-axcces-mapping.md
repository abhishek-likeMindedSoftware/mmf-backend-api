# Questionnaire configuration: Axcces mapping and gap analysis

Written for: the MyMassFuture and Axcces teams, to decide what can be shared.
Status: **candidates only**. The `AxccesEquivalent` column on the question types in the console (Questionnaire group) is **left blank on purpose** until someone on the Axcces team confirms each row.

## Where each side keeps its configuration

| | MyMassFuture | Axcces (profile config) |
|---|---|---|
| Set of questions | `Questionnaire` (code, version, status, effective date) | `ProfileTemplate` |
| Group of questions | `QuestionSection` (area, screen, repeatable, max repeats, show-when) | `ProfileSection`, linked through `ProfileTemplateSection` |
| One question | `Question` (field key, label, help, type, options or lookup, required flag, source, student editable, validation, calculation, show-when, shared with institution) | `ProfileQuestion` (question key, label, help, placeholder, field type, required, person role, audience, rules JSON, lookup category, config JSON, uploader) |
| Type of answer | `QuestionTypeDefinition` (22 rows, see below) | `ProfileFieldTypeEnum` (20 values) |
| Stored answer | `Answer` per questionnaire version; core fields also typed columns on `Student` | `ProfileAnswer` (value text, number, date, bool, lookup id, JSON, signature) |

Source files: `Axcces.Core/Enums/ProfileFieldTypeEnum.cs`, `Axcces.Core/Entities/ProfileConfig/ProfileQuestion.cs`, and in this repo `MyMassFuture.Core/Entities/Questionnaire.cs`.

## Question types: candidate matches

"Candidate" means the meaning looks the same. It is not a confirmed mapping.

| MyMassFuture type | Uses | Candidate Axcces type | Note |
|---|---|---|---|
| Text | 8 | ShortText | |
| Long text | 2 | LongText | |
| Number | 3 | Number | |
| Decimal | 1 | Number | Axcces stores numbers in one column; decimals would be a rule, not a type. |
| Currency | 4 | Currency | |
| Date | 2 | Date | |
| Year | 2 | Number | No year type in Axcces; a range rule would do. |
| Email | 2 | Email | |
| Phone | 2 | Phone | |
| Checkbox | 11 | YesNo | Our checkbox is also an attestation with a timestamp. Check that Axcces records when. |
| Toggle | 3 | YesNo | |
| Single select | 13 | SingleChoice | Axcces reads options from a lookup category. |
| Multi select | 4 | MultiChoice | |
| Ranking | 1 | none found | Ordered choice, used once (college priorities). |
| Matrix | 1 | Table or PresetTable | Closest is PresetTable (fixed rows, one editable column). |
| Address | 1 | none found | Axcces would use several fields. |
| File upload | 1 | File | Axcces keeps the files in tenant documents. |
| Signature (typed) | 1 | none found | Axcces `Signature` is a captured drawing, not a typed name. |
| Display (read-only) | 5 | Content | |
| Calculation | 9 | Calculated | Axcces names a measure; ours uses an expression. |
| Hidden | 5 | none found | |
| Reference | 11 | none found | Points at a field defined in another section. |

## Gaps in our configuration model, compared with Axcces

1. **Audience and person role.** Axcces says who answers (the person's role) and who sees the question (audience). We have "Student editable" and "Shared with institution" instead. These cover less.
2. **Rules.** Axcces keeps rules as JSON on the question. We keep validation, calculation and show-when as text. Nothing in the portal evaluates the text yet; it documents intent.
3. **Per-question config.** Axcces has a config JSON for table columns, masks and calculation measures. We have no equivalent, so Matrix and Address are described but not configurable.
4. **Active flag.** Axcces can switch a question off. We version the whole questionnaire instead.
5. **Placeholder text.** Axcces has it; we do not.
6. **Template reuse.** Axcces links sections to templates and questions to sections (many to many). Ours is a strict tree: a question belongs to one section.
7. **Versioning.** We version and publish the whole questionnaire with an effective date. Confirm how Axcces versions a template before reusing either side.

## What I did not check

I did not compare how each system **renders** a type, or how answers are exported. Only the configuration shape was read.
