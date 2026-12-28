
# TaxBrowserSnapshotSaveRequest


## Properties

Name | Type
------------ | -------------
`taxpayerNumber` | string
`snapshots` | [Array&lt;TaxBrowserSnapshotInput&gt;](TaxBrowserSnapshotInput.md)

## Example

```typescript
import type { TaxBrowserSnapshotSaveRequest } from ''

// TODO: Update the object below with actual values
const example = {
  "taxpayerNumber": null,
  "snapshots": null,
} satisfies TaxBrowserSnapshotSaveRequest

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as TaxBrowserSnapshotSaveRequest
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


