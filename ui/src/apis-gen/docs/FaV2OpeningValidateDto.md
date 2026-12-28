
# FaV2OpeningValidateDto


## Properties

Name | Type
------------ | -------------
`ready` | boolean
`differenceTotal` | number
`trialBalanced` | boolean
`trialDebit` | number
`trialCredit` | number
`firstMonthCharge` | number
`lines` | [Array&lt;FaV2BalanceLineDto&gt;](FaV2BalanceLineDto.md)
`rowErrors` | [Array&lt;FaV2RowError&gt;](FaV2RowError.md)

## Example

```typescript
import type { FaV2OpeningValidateDto } from ''

// TODO: Update the object below with actual values
const example = {
  "ready": null,
  "differenceTotal": null,
  "trialBalanced": null,
  "trialDebit": null,
  "trialCredit": null,
  "firstMonthCharge": null,
  "lines": null,
  "rowErrors": null,
} satisfies FaV2OpeningValidateDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as FaV2OpeningValidateDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


