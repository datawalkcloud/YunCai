
# FaV2InventoryLineDto


## Properties

Name | Type
------------ | -------------
`id` | string
`assetId` | string
`code` | string
`name` | string
`model` | string
`dept` | string
`location` | string
`bookStatusText` | string
`result` | number
`processed` | boolean
`documentId` | string
`frozenVersionId` | string
`actualLocation` | string
`actualOccupant` | string
`evidenceRef` | string
`decision` | number
`note` | string
`revision` | number

## Example

```typescript
import type { FaV2InventoryLineDto } from ''

// TODO: Update the object below with actual values
const example = {
  "id": null,
  "assetId": null,
  "code": null,
  "name": null,
  "model": null,
  "dept": null,
  "location": null,
  "bookStatusText": null,
  "result": null,
  "processed": null,
  "documentId": null,
  "frozenVersionId": null,
  "actualLocation": null,
  "actualOccupant": null,
  "evidenceRef": null,
  "decision": null,
  "note": null,
  "revision": null,
} satisfies FaV2InventoryLineDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as FaV2InventoryLineDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


