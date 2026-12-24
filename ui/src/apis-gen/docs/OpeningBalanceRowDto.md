
# OpeningBalanceRowDto


## Properties

Name | Type
------------ | -------------
`currencyIds` | Array&lt;string&gt;
`foreignBalances` | [Array&lt;ForeignBalanceDto&gt;](ForeignBalanceDto.md)
`accountId` | string
`code` | string
`name` | string
`category` | number
`direction` | number
`level` | number
`isLeaf` | boolean
`isQuantityAccounted` | boolean
`unit` | string
`isAssistAccounted` | boolean
`assistDims` | [Array&lt;AssistDimDto&gt;](AssistDimDto.md)
`debitAccum` | number
`creditAccum` | number
`assistRows` | [Array&lt;OpeningAssistRowDto&gt;](OpeningAssistRowDto.md)
`hasUnassigned` | boolean
`openingBalance` | number
`openingQuantity` | number
`debit` | number
`credit` | number
`yearOpeningBalance` | number

## Example

```typescript
import type { OpeningBalanceRowDto } from ''

// TODO: Update the object below with actual values
const example = {
  "currencyIds": null,
  "foreignBalances": null,
  "accountId": null,
  "code": null,
  "name": null,
  "category": null,
  "direction": null,
  "level": null,
  "isLeaf": null,
  "isQuantityAccounted": null,
  "unit": null,
  "isAssistAccounted": null,
  "assistDims": null,
  "debitAccum": null,
  "creditAccum": null,
  "assistRows": null,
  "hasUnassigned": null,
  "openingBalance": null,
  "openingQuantity": null,
  "debit": null,
  "credit": null,
  "yearOpeningBalance": null,
} satisfies OpeningBalanceRowDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as OpeningBalanceRowDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


