
# FixedAssetChangeOrderDto


## Properties

Name | Type
------------ | -------------
`id` | string
`assetId` | string
`assetCode` | string
`assetName` | string
`kind` | number
`kindText` | string
`period` | string
`snapshot` | string
`initiator` | string
`changeId` | string
`voucherText` | string
`createdAt` | Date

## Example

```typescript
import type { FixedAssetChangeOrderDto } from ''

// TODO: Update the object below with actual values
const example = {
  "id": null,
  "assetId": null,
  "assetCode": null,
  "assetName": null,
  "kind": null,
  "kindText": null,
  "period": null,
  "snapshot": null,
  "initiator": null,
  "changeId": null,
  "voucherText": null,
  "createdAt": null,
} satisfies FixedAssetChangeOrderDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as FixedAssetChangeOrderDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


