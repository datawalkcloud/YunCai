
# FaV2ReconciliationDto


## Properties

Name | Type
------------ | -------------
`period` | number
`openingCost` | number
`costChange` | number
`depreciation` | number
`outCost` | number
`closingCost` | number
`closingAccum` | number
`closingImpair` | number
`expectedCardCount` | number
`actualCardCount` | number
`missingSourceCount` | number
`unpostedAmount` | number
`differences` | [Array&lt;FaV2RowError&gt;](FaV2RowError.md)

## Example

```typescript
import type { FaV2ReconciliationDto } from ''

// TODO: Update the object below with actual values
const example = {
  "period": null,
  "openingCost": null,
  "costChange": null,
  "depreciation": null,
  "outCost": null,
  "closingCost": null,
  "closingAccum": null,
  "closingImpair": null,
  "expectedCardCount": null,
  "actualCardCount": null,
  "missingSourceCount": null,
  "unpostedAmount": null,
  "differences": null,
} satisfies FaV2ReconciliationDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as FaV2ReconciliationDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


