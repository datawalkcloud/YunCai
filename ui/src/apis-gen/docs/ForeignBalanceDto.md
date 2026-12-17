
# ForeignBalanceDto


## Properties

Name | Type
------------ | -------------
`currencyId` | string
`foreignAmount` | number
`exchangeRate` | number
`convertType` | number

## Example

```typescript
import type { ForeignBalanceDto } from ''

// TODO: Update the object below with actual values
const example = {
  "currencyId": null,
  "foreignAmount": null,
  "exchangeRate": null,
  "convertType": null,
} satisfies ForeignBalanceDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as ForeignBalanceDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


