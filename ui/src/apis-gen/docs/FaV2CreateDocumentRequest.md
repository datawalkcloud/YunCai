
# FaV2CreateDocumentRequest


## Properties

Name | Type
------------ | -------------
`kind` | number
`way` | string
`docDate` | Date
`period` | number
`reason` | string
`lines` | [Array&lt;FaV2DocumentLineInput&gt;](FaV2DocumentLineInput.md)
`externalRef` | string
`reversesId` | string

## Example

```typescript
import type { FaV2CreateDocumentRequest } from ''

// TODO: Update the object below with actual values
const example = {
  "kind": null,
  "way": null,
  "docDate": null,
  "period": null,
  "reason": null,
  "lines": null,
  "externalRef": null,
  "reversesId": null,
} satisfies FaV2CreateDocumentRequest

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as FaV2CreateDocumentRequest
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


