
# FaV2PostingSourceDto


## Properties

Name | Type
------------ | -------------
`movementId` | string
`assetId` | string
`kind` | number
`accountId` | string
`side` | number
`amount` | number
`summary` | string

## Example

```typescript
import type { FaV2PostingSourceDto } from ''

// TODO: Update the object below with actual values
const example = {
  "movementId": null,
  "assetId": null,
  "kind": null,
  "accountId": null,
  "side": null,
  "amount": null,
  "summary": null,
} satisfies FaV2PostingSourceDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as FaV2PostingSourceDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


