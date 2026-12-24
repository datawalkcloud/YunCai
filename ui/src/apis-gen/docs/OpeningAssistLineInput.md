
# OpeningAssistLineInput


## Properties

Name | Type
------------ | -------------
`id` | string
`currencyId` | string
`assists` | [Array&lt;AssistRefDto&gt;](AssistRefDto.md)
`amount` | number
`quantity` | number
`debitAccum` | number
`creditAccum` | number
`foreignAmount` | number
`exchangeRate` | number
`convertType` | number
`expectedVersion` | number
`_delete` | boolean

## Example

```typescript
import type { OpeningAssistLineInput } from ''

// TODO: Update the object below with actual values
const example = {
  "id": null,
  "currencyId": null,
  "assists": null,
  "amount": null,
  "quantity": null,
  "debitAccum": null,
  "creditAccum": null,
  "foreignAmount": null,
  "exchangeRate": null,
  "convertType": null,
  "expectedVersion": null,
  "_delete": null,
} satisfies OpeningAssistLineInput

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as OpeningAssistLineInput
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


