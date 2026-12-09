
# TaxExtensionResultRequest


## Properties

Name | Type
------------ | -------------
`token` | string
`idempotencyKey` | string
`success` | boolean
`resultJson` | string
`suggestion` | string
`needsHuman` | boolean

## Example

```typescript
import type { TaxExtensionResultRequest } from ''

// TODO: Update the object below with actual values
const example = {
  "token": null,
  "idempotencyKey": null,
  "success": null,
  "resultJson": null,
  "suggestion": null,
  "needsHuman": null,
} satisfies TaxExtensionResultRequest

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as TaxExtensionResultRequest
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


