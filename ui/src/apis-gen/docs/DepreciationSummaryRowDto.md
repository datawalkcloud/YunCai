
# DepreciationSummaryRowDto


## Properties

Name | Type
------------ | -------------
`groupName` | string
`assetCount` | number
`originValue` | number
`periodDepreciation` | number
`yearAccumulated` | number
`totalAccumulated` | number
`netValue` | number

## Example

```typescript
import type { DepreciationSummaryRowDto } from ''

// TODO: Update the object below with actual values
const example = {
  "groupName": null,
  "assetCount": null,
  "originValue": null,
  "periodDepreciation": null,
  "yearAccumulated": null,
  "totalAccumulated": null,
  "netValue": null,
} satisfies DepreciationSummaryRowDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as DepreciationSummaryRowDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


