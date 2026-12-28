
# FaV2BalanceLineDto


## Properties

Name | Type
------------ | -------------
`accountId` | string
`role` | number
`scope` | number
`assistKey` | string
`assistLabels` | string
`glAmount` | number
`cardAmount` | number
`difference` | number
`accountLabel` | string
`proposalAction` | number
`targetAmount` | number

## Example

```typescript
import type { FaV2BalanceLineDto } from ''

// TODO: Update the object below with actual values
const example = {
  "accountId": null,
  "role": null,
  "scope": null,
  "assistKey": null,
  "assistLabels": null,
  "glAmount": null,
  "cardAmount": null,
  "difference": null,
  "accountLabel": null,
  "proposalAction": null,
  "targetAmount": null,
} satisfies FaV2BalanceLineDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as FaV2BalanceLineDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


