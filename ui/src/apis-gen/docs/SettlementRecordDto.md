
# SettlementRecordDto


## Properties

Name | Type
------------ | -------------
`id` | string
`assistType` | number
`assistTypeText` | string
`assistItemId` | string
`assistItemCode` | string
`assistItemName` | string
`date` | Date
`memo` | string
`totalAmount` | number
`allocations` | [Array&lt;SettlementAllocationDto&gt;](SettlementAllocationDto.md)

## Example

```typescript
import type { SettlementRecordDto } from ''

// TODO: Update the object below with actual values
const example = {
  "id": null,
  "assistType": null,
  "assistTypeText": null,
  "assistItemId": null,
  "assistItemCode": null,
  "assistItemName": null,
  "date": null,
  "memo": null,
  "totalAmount": null,
  "allocations": null,
} satisfies SettlementRecordDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as SettlementRecordDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


