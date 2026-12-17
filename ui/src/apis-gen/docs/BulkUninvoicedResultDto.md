
# BulkUninvoicedResultDto


## Properties

Name | Type
------------ | -------------
`affected` | number
`skipped` | number
`failures` | Array&lt;string&gt;

## Example

```typescript
import type { BulkUninvoicedResultDto } from ''

// TODO: Update the object below with actual values
const example = {
  "affected": null,
  "skipped": null,
  "failures": null,
} satisfies BulkUninvoicedResultDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as BulkUninvoicedResultDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


