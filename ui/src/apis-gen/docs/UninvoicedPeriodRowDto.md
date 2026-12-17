
# UninvoicedPeriodRowDto


## Properties

Name | Type
------------ | -------------
`taxPeriod` | number
`incomeWithTax` | number
`incomeTax` | number
`expenseWithTax` | number

## Example

```typescript
import type { UninvoicedPeriodRowDto } from ''

// TODO: Update the object below with actual values
const example = {
  "taxPeriod": null,
  "incomeWithTax": null,
  "incomeTax": null,
  "expenseWithTax": null,
} satisfies UninvoicedPeriodRowDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as UninvoicedPeriodRowDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


