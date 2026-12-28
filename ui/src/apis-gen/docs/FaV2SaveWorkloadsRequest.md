
# FaV2SaveWorkloadsRequest


## Properties

Name | Type
------------ | -------------
`period` | number
`items` | [Array&lt;FaV2WorkloadItemInput&gt;](FaV2WorkloadItemInput.md)
`inputRevision` | number

## Example

```typescript
import type { FaV2SaveWorkloadsRequest } from ''

// TODO: Update the object below with actual values
const example = {
  "period": null,
  "items": null,
  "inputRevision": null,
} satisfies FaV2SaveWorkloadsRequest

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as FaV2SaveWorkloadsRequest
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


