
# CurrencyRateDto


## Properties

Name | Type
------------ | -------------
`id` | string
`currencyId` | string
`currencyCode` | string
`currencyName` | string
`period` | number
`rate` | number
`convertType` | number
`source` | string
`fetchedAt` | Date

## Example

```typescript
import type { CurrencyRateDto } from ''

// TODO: Update the object below with actual values
const example = {
  "id": null,
  "currencyId": null,
  "currencyCode": null,
  "currencyName": null,
  "period": null,
  "rate": null,
  "convertType": null,
  "source": null,
  "fetchedAt": null,
} satisfies CurrencyRateDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as CurrencyRateDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


