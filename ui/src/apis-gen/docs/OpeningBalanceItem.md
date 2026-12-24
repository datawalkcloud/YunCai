
# OpeningBalanceItem


## Properties

Name | Type
------------ | -------------
`accountId` | string
`foreignBalances` | [Array&lt;ForeignBalanceDto&gt;](ForeignBalanceDto.md)
`amount` | number
`quantity` | number
`debitAccum` | number
`creditAccum` | number
`assistLines` | [Array&lt;OpeningAssistLineInput&gt;](OpeningAssistLineInput.md)

## Example

```typescript
import type { OpeningBalanceItem } from ''

// TODO: Update the object below with actual values
const example = {
  "accountId": null,
  "foreignBalances": null,
  "amount": null,
  "quantity": null,
  "debitAccum": null,
  "creditAccum": null,
  "assistLines": null,
} satisfies OpeningBalanceItem

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as OpeningBalanceItem
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


