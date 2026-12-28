
# FaV2ReportRowDto


## Properties

Name | Type
------------ | -------------
`assetId` | string
`period` | number
`accountId` | string
`documentId` | string
`label` | string
`openingCost` | number
`costChange` | number
`depreciation` | number
`outCost` | number
`closingCost` | number
`closingAccum` | number
`closingImpair` | number
`amount` | number

## Example

```typescript
import type { FaV2ReportRowDto } from ''

// TODO: Update the object below with actual values
const example = {
  "assetId": null,
  "period": null,
  "accountId": null,
  "documentId": null,
  "label": null,
  "openingCost": null,
  "costChange": null,
  "depreciation": null,
  "outCost": null,
  "closingCost": null,
  "closingAccum": null,
  "closingImpair": null,
  "amount": null,
} satisfies FaV2ReportRowDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as FaV2ReportRowDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


