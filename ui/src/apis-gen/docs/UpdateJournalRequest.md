
# UpdateJournalRequest


## Properties

Name | Type
------------ | -------------
`name` | string
`code` | string
`currency` | string
`accountId` | string
`openingBalance` | number
`isEnabled` | boolean
`bankName` | string
`bankAccountNo` | string

## Example

```typescript
import type { UpdateJournalRequest } from ''

// TODO: Update the object below with actual values
const example = {
  "name": null,
  "code": null,
  "currency": null,
  "accountId": null,
  "openingBalance": null,
  "isEnabled": null,
  "bankName": null,
  "bankAccountNo": null,
} satisfies UpdateJournalRequest

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as UpdateJournalRequest
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


