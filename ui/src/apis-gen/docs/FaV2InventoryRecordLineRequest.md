
# FaV2InventoryRecordLineRequest


## Properties

Name | Type
------------ | -------------
`result` | number
`note` | string
`actualLocation` | string
`actualOccupant` | string
`evidenceRef` | string
`expectedRevision` | number

## Example

```typescript
import type { FaV2InventoryRecordLineRequest } from ''

// TODO: Update the object below with actual values
const example = {
  "result": null,
  "note": null,
  "actualLocation": null,
  "actualOccupant": null,
  "evidenceRef": null,
  "expectedRevision": null,
} satisfies FaV2InventoryRecordLineRequest

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as FaV2InventoryRecordLineRequest
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


