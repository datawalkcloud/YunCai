
# OpeningAssistRowDto


## Properties

Name | Type
------------ | -------------
`id` | string
`comboKey` | string
`assists` | [Array&lt;AssistRefDto&gt;](AssistRefDto.md)
`currencyId` | string
`foreignAmount` | number
`exchangeRate` | number
`convertType` | number
`openingBalance` | number
`openingQuantity` | number
`debitAccum` | number
`creditAccum` | number
`yearOpeningBalance` | number
`version` | number

## Example

```typescript
import type { OpeningAssistRowDto } from ''

// TODO: Update the object below with actual values
const example = {
  "id": null,
  "comboKey": null,
  "assists": null,
  "currencyId": null,
  "foreignAmount": null,
  "exchangeRate": null,
  "convertType": null,
  "openingBalance": null,
  "openingQuantity": null,
  "debitAccum": null,
  "creditAccum": null,
  "yearOpeningBalance": null,
  "version": null,
} satisfies OpeningAssistRowDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as OpeningAssistRowDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


