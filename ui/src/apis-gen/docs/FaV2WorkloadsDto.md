
# FaV2WorkloadsDto


## Properties

Name | Type
------------ | -------------
`period` | number
`inputRevision` | number
`items` | [Array&lt;FaV2WorkloadResultItem&gt;](FaV2WorkloadResultItem.md)
`missingAssetIds` | Array&lt;string&gt;

## Example

```typescript
import type { FaV2WorkloadsDto } from ''

// TODO: Update the object below with actual values
const example = {
  "period": null,
  "inputRevision": null,
  "items": null,
  "missingAssetIds": null,
} satisfies FaV2WorkloadsDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as FaV2WorkloadsDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


