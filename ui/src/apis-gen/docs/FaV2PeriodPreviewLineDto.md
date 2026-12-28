
# FaV2PeriodPreviewLineDto


## Properties

Name | Type
------------ | -------------
`assetId` | string
`code` | string
`name` | string
`policyVersionId` | string
`openingCost` | number
`openingAccum` | number
`openingImpair` | number
`costChange` | number
`accumChange` | number
`impairChange` | number
`outCost` | number
`charge` | number
`closingCost` | number
`closingAccum` | number
`closingImpair` | number
`zeroReason` | number
`formula` | string
`expenses` | [Array&lt;FaV2ExpenseLineDto&gt;](FaV2ExpenseLineDto.md)

## Example

```typescript
import type { FaV2PeriodPreviewLineDto } from ''

// TODO: Update the object below with actual values
const example = {
  "assetId": null,
  "code": null,
  "name": null,
  "policyVersionId": null,
  "openingCost": null,
  "openingAccum": null,
  "openingImpair": null,
  "costChange": null,
  "accumChange": null,
  "impairChange": null,
  "outCost": null,
  "charge": null,
  "closingCost": null,
  "closingAccum": null,
  "closingImpair": null,
  "zeroReason": null,
  "formula": null,
  "expenses": null,
} satisfies FaV2PeriodPreviewLineDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as FaV2PeriodPreviewLineDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


