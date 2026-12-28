
# FaV2DocumentLineInput


## Properties

Name | Type
------------ | -------------
`assetId` | string
`expectedSeq` | number
`costDelta` | number
`accumDelta` | number
`proceedsExTax` | number
`outputTax` | number
`fee` | number
`inputTax` | number
`counterAccountId` | string
`targetCategoryId` | string
`targetDeptId` | string
`targetProjectId` | string
`afterJson` | string
`impairDelta` | number

## Example

```typescript
import type { FaV2DocumentLineInput } from ''

// TODO: Update the object below with actual values
const example = {
  "assetId": null,
  "expectedSeq": null,
  "costDelta": null,
  "accumDelta": null,
  "proceedsExTax": null,
  "outputTax": null,
  "fee": null,
  "inputTax": null,
  "counterAccountId": null,
  "targetCategoryId": null,
  "targetDeptId": null,
  "targetProjectId": null,
  "afterJson": null,
  "impairDelta": null,
} satisfies FaV2DocumentLineInput

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as FaV2DocumentLineInput
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


