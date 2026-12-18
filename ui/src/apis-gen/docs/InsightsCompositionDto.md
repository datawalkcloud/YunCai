
# InsightsCompositionDto


## Properties

Name | Type
------------ | -------------
`standards` | [Array&lt;InsightsNameValueDto&gt;](InsightsNameValueDto.md)
`taxpayerTypes` | [Array&lt;InsightsNameValueDto&gt;](InsightsNameValueDto.md)
`regions` | [Array&lt;InsightsNameValueDto&gt;](InsightsNameValueDto.md)

## Example

```typescript
import type { InsightsCompositionDto } from ''

// TODO: Update the object below with actual values
const example = {
  "standards": null,
  "taxpayerTypes": null,
  "regions": null,
} satisfies InsightsCompositionDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as InsightsCompositionDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


