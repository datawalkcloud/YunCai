
# AmortizationPeriodDto


## Properties

Name | Type
------------ | -------------
`period` | number
`periodText` | string
`amount` | number
`done` | boolean
`voucherId` | string
`voucherLabel` | string

## Example

```typescript
import type { AmortizationPeriodDto } from ''

// TODO: Update the object below with actual values
const example = {
  "period": null,
  "periodText": null,
  "amount": null,
  "done": null,
  "voucherId": null,
  "voucherLabel": null,
} satisfies AmortizationPeriodDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as AmortizationPeriodDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


