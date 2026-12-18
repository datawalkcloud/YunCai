
# FetchRatesResult


## Properties

Name | Type
------------ | -------------
`period` | number
`quoteDate` | Date
`updated` | Array&lt;string&gt;
`skipped` | Array&lt;string&gt;

## Example

```typescript
import type { FetchRatesResult } from ''

// TODO: Update the object below with actual values
const example = {
  "period": null,
  "quoteDate": null,
  "updated": null,
  "skipped": null,
} satisfies FetchRatesResult

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as FetchRatesResult
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


