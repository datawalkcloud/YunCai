
# SettlementAllocationDto


## Properties

Name | Type
------------ | -------------
`id` | string
`voucherEntryId` | string
`voucherLabel` | string
`date` | Date
`summary` | string
`amount` | number

## Example

```typescript
import type { SettlementAllocationDto } from ''

// TODO: Update the object below with actual values
const example = {
  "id": null,
  "voucherEntryId": null,
  "voucherLabel": null,
  "date": null,
  "summary": null,
  "amount": null,
} satisfies SettlementAllocationDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as SettlementAllocationDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


