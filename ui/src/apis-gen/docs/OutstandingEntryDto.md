
# OutstandingEntryDto


## Properties

Name | Type
------------ | -------------
`voucherEntryId` | string
`voucherId` | string
`voucherLabel` | string
`date` | Date
`summary` | string
`accountId` | string
`accountCode` | string
`accountName` | string
`direction` | string
`grossAmount` | number
`settledAmount` | number
`unsettledAmount` | number

## Example

```typescript
import type { OutstandingEntryDto } from ''

// TODO: Update the object below with actual values
const example = {
  "voucherEntryId": null,
  "voucherId": null,
  "voucherLabel": null,
  "date": null,
  "summary": null,
  "accountId": null,
  "accountCode": null,
  "accountName": null,
  "direction": null,
  "grossAmount": null,
  "settledAmount": null,
  "unsettledAmount": null,
} satisfies OutstandingEntryDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as OutstandingEntryDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


