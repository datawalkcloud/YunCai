
# TaxExtensionTaskStatusDto


## Properties

Name | Type
------------ | -------------
`taskId` | string
`kind` | number
`status` | string
`success` | boolean
`resultJson` | string
`suggestion` | string
`createdAt` | Date
`finishedAt` | Date

## Example

```typescript
import type { TaxExtensionTaskStatusDto } from ''

// TODO: Update the object below with actual values
const example = {
  "taskId": null,
  "kind": null,
  "status": null,
  "success": null,
  "resultJson": null,
  "suggestion": null,
  "createdAt": null,
  "finishedAt": null,
} satisfies TaxExtensionTaskStatusDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as TaxExtensionTaskStatusDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


