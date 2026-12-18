
# SaveSettlementRequest


## Properties

Name | Type
------------ | -------------
`assistType` | number
`assistItemId` | string
`date` | Date
`memo` | string
`allocations` | [Array&lt;SaveSettlementAllocationRequest&gt;](SaveSettlementAllocationRequest.md)

## Example

```typescript
import type { SaveSettlementRequest } from ''

// TODO: Update the object below with actual values
const example = {
  "assistType": null,
  "assistItemId": null,
  "date": null,
  "memo": null,
  "allocations": null,
} satisfies SaveSettlementRequest

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as SaveSettlementRequest
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


