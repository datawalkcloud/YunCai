
# FaV2ExpenseLineDto


## Properties

Name | Type
------------ | -------------
`allocationId` | string
`debitAccountId` | string
`deptId` | string
`projectId` | string
`amount` | number

## Example

```typescript
import type { FaV2ExpenseLineDto } from ''

// TODO: Update the object below with actual values
const example = {
  "allocationId": null,
  "debitAccountId": null,
  "deptId": null,
  "projectId": null,
  "amount": null,
} satisfies FaV2ExpenseLineDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as FaV2ExpenseLineDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


