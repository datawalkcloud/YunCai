
# AmortizationPlanDto


## Properties

Name | Type
------------ | -------------
`id` | string
`name` | string
`kind` | number
`kindText` | string
`debitAccountId` | string
`debitAccountCode` | string
`debitAccountName` | string
`creditAccountId` | string
`creditAccountCode` | string
`creditAccountName` | string
`totalAmount` | number
`periodCount` | number
`startPeriod` | number
`startPeriodText` | string
`endPeriod` | number
`endPeriodText` | string
`summary` | string
`amountPerPeriod` | number
`executedCount` | number
`executedAmount` | number
`remainingAmount` | number
`isCompleted` | boolean
`periods` | [Array&lt;AmortizationPeriodDto&gt;](AmortizationPeriodDto.md)

## Example

```typescript
import type { AmortizationPlanDto } from ''

// TODO: Update the object below with actual values
const example = {
  "id": null,
  "name": null,
  "kind": null,
  "kindText": null,
  "debitAccountId": null,
  "debitAccountCode": null,
  "debitAccountName": null,
  "creditAccountId": null,
  "creditAccountCode": null,
  "creditAccountName": null,
  "totalAmount": null,
  "periodCount": null,
  "startPeriod": null,
  "startPeriodText": null,
  "endPeriod": null,
  "endPeriodText": null,
  "summary": null,
  "amountPerPeriod": null,
  "executedCount": null,
  "executedAmount": null,
  "remainingAmount": null,
  "isCompleted": null,
  "periods": null,
} satisfies AmortizationPlanDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as AmortizationPlanDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


