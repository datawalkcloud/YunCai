
# RecognitionResult


## Properties

Name | Type
------------ | -------------
`clientId` | string
`status` | string
`invoiceId` | string
`issues` | [Array&lt;RecognitionIssue&gt;](RecognitionIssue.md)

## Example

```typescript
import type { RecognitionResult } from ''

// TODO: Update the object below with actual values
const example = {
  "clientId": null,
  "status": null,
  "invoiceId": null,
  "issues": null,
} satisfies RecognitionResult

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as RecognitionResult
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


