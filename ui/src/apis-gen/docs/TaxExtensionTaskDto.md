
# TaxExtensionTaskDto


## Properties

Name | Type
------------ | -------------
`taskId` | string
`accountSetId` | string
`kind` | number
`payload` | string
`idempotencyKey` | string
`createdAt` | Date

## Example

```typescript
import type { TaxExtensionTaskDto } from ''

// TODO: Update the object below with actual values
const example = {
  "taskId": null,
  "accountSetId": null,
  "kind": null,
  "payload": null,
  "idempotencyKey": null,
  "createdAt": null,
} satisfies TaxExtensionTaskDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as TaxExtensionTaskDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


