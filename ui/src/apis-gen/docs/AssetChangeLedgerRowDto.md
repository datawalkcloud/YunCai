
# AssetChangeLedgerRowDto


## Properties

Name | Type
------------ | -------------
`period` | string
`assetCode` | string
`categoryName` | string
`assetName` | string
`kindText` | string
`before` | string
`after` | string
`amount` | number
`voucherText` | string

## Example

```typescript
import type { AssetChangeLedgerRowDto } from ''

// TODO: Update the object below with actual values
const example = {
  "period": null,
  "assetCode": null,
  "categoryName": null,
  "assetName": null,
  "kindText": null,
  "before": null,
  "after": null,
  "amount": null,
  "voucherText": null,
} satisfies AssetChangeLedgerRowDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as AssetChangeLedgerRowDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


