
# SaveAmortizationPlanRequest


## Properties

Name | Type
------------ | -------------
`name` | string
`kind` | number
`debitAccountId` | string
`creditAccountId` | string
`totalAmount` | number
`periodCount` | number
`startPeriod` | number
`summary` | string

## Example

```typescript
import type { SaveAmortizationPlanRequest } from ''

// TODO: Update the object below with actual values
const example = {
  "name": null,
  "kind": null,
  "debitAccountId": null,
  "creditAccountId": null,
  "totalAmount": null,
  "periodCount": null,
  "startPeriod": null,
  "summary": null,
} satisfies SaveAmortizationPlanRequest

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as SaveAmortizationPlanRequest
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


