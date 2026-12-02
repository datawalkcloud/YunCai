
# IncomeStatementLineDto


## Properties

Name | Type
------------ | -------------
`line` | number
`current` | number
`yearToDate` | number
`lastYear` | number
`formulaCurrent` | string
`formulaYearToDate` | string

## Example

```typescript
import type { IncomeStatementLineDto } from ''

// TODO: Update the object below with actual values
const example = {
  "line": null,
  "current": null,
  "yearToDate": null,
  "lastYear": null,
  "formulaCurrent": null,
  "formulaYearToDate": null,
} satisfies IncomeStatementLineDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as IncomeStatementLineDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


