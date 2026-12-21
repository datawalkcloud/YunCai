
# SaveVoucherTemplateRequest


## Properties

Name | Type
------------ | -------------
`name` | string
`type` | number
`summary` | string
`direction` | number
`summaryKeywords` | string
`goodsKeywords` | string
`partnerKeywords` | string
`typeKeywords` | string
`priority` | number
`isEnabled` | boolean
`lines` | [Array&lt;SaveVoucherTemplateLineRequest&gt;](SaveVoucherTemplateLineRequest.md)

## Example

```typescript
import type { SaveVoucherTemplateRequest } from ''

// TODO: Update the object below with actual values
const example = {
  "name": null,
  "type": null,
  "summary": null,
  "direction": null,
  "summaryKeywords": null,
  "goodsKeywords": null,
  "partnerKeywords": null,
  "typeKeywords": null,
  "priority": null,
  "isEnabled": null,
  "lines": null,
} satisfies SaveVoucherTemplateRequest

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as SaveVoucherTemplateRequest
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


