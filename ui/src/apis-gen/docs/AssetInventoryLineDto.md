
# AssetInventoryLineDto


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
`resultText` | string
`note` | string
`processed` | boolean

## Example

```typescript
import type { AssetInventoryLineDto } from ''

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
  "resultText": null,
  "note": null,
  "processed": null,
} satisfies AssetInventoryLineDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as AssetInventoryLineDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


